import AuthenticationServices
import ViewInspector
import VouchaAPI
import VouchaAuth
import VouchaCore
@testable import VouchaFeatures
import VouchaLocalization
import VouchaModels
import VouchaTestSupport
import XCTest

@MainActor
final class MFAChallengeViewModelTests: XCTestCase {
    override func setUp() {
        super.setUp()
        CannedFeedURLProtocol.reset()
    }

    func makeViewModel(loginAttemptId: String = "attempt-123", now: Date = Date()) -> MFAChallengeViewModel {
        let config = AppConfig(baseURL: URL(string: "http://localhost:2999")!, turnstileSiteKey: "test-site-key")
        let cookieStorage = HTTPCookieStorage()
        let apiClient = APIClient(
            config: config,
            cookieStorage: cookieStorage,
            protocolClasses: [CannedFeedURLProtocol.self], now: { now }
        )
        let sessionManager = SessionManager(client: apiClient)
        let service = SignInService(client: apiClient, sessionManager: sessionManager)
        return MFAChallengeViewModel(loginAttemptId: loginAttemptId, signInService: service)
    }

    private func makeIdentityJSON() -> Data {
        PrivateUserTestFixture.identityEnvelope(id: "u1", membershipPlan: "free")
    }

    func testPasskeyButtonKeepsTheAttemptOnRejectionAndCompletesWithFreshOptions() async throws {
        let base = "/api/v1/auth/mfa/passkeys/authentication/"
        let member = "00000000-0000-7000-8000-000000000701"
        let attempt = "00000000-0000-7000-8000-000000000731"
        let model = makeViewModel(loginAttemptId: attempt)
        model.passkeyProvider = { TestAssertion() }
        let view = MFAChallengeView(viewModel: model, onSuccess: {})
        CannedFeedURLProtocol.handlers[base + "options"] = (
            ApiFixtureLoader.data("native.auth.mfa.passkeys.options"), 200
        )
        CannedFeedURLProtocol.handlers[base + "verification"] = (
            ApiFixtureLoader.data("native.auth.mfa.passkeys.rejected"), 401
        )
        try view.inspect().find(button: "Use a Passkey").tap()
        model.startPasskey()
        await model.passkeyTask?.value
        XCTAssertFalse(model.didSucceed)
        XCTAssertNoThrow(try view.inspect().find(text: "Unable to verify. Please try again."))
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(base + "options"), 1)

        let reply = ApiFixtureLoader.data("native.auth.mfa.passkeys.verified")
        // The fixture's opaque token labels need an expiry for the native cookie store.
        let payload = Data(#"{"exp":4102444800}"#.utf8).base64EncodedString().replacingOccurrences(of: "=", with: "")
        let verified = String(decoding: reply, as: UTF8.self)
            .replacingOccurrences(of: "fixture-session-jwt", with: "session.\(payload).fixture")
            .replacingOccurrences(of: "fixture-device-jwt", with: "device.\(payload).fixture")
        CannedFeedURLProtocol.handlers[base + "verification"] = (Data(verified.utf8), 200)
        CannedFeedURLProtocol.handlers["/api/v1/my/identity"] = (
            PrivateUserTestFixture.identityEnvelope(id: member, membershipPlan: "free"), 200
        )
        try view.inspect().find(button: "Use a Passkey").tap()
        await model.passkeyTask?.value
        XCTAssertTrue(model.didSucceed)
        XCTAssertNil(model.errorMessage)
        let requests = CannedFeedURLProtocol.capturedRequests.filter { $0.url.path.hasPrefix(base) }
        XCTAssertEqual(requests.map(\.url.lastPathComponent), ["options", "verification", "options", "verification"])
        for request in requests {
            XCTAssertEqual(request.method, "POST")
            let body = try XCTUnwrap(request.body)
            XCTAssertTrue(body.contains(attempt))
            if request.url.lastPathComponent == "verification" {
                XCTAssertTrue(body.contains("clientDataJSON"))
            }
        }
    }

    struct TestAssertion: FreshPasskeyAssertion {
        func assertion(options: ReAuthPasskeyOptions) async throws -> DecodedJSONObject {
            XCTAssertEqual(options.rpId, "voucha.ai")
            return try JSONDecoder().decode(
                DecodedJSONObject.self, from: Data(#"{"response":{"clientDataJSON":"fixture"}}"#.utf8)
            )
        }
    }

    func testCancellingAPasskeyDoesNotSubmitAnAssertionAndKeepsCodeEntry() async {
        let model = makeViewModel()
        model.code = "123456"
        model.passkeyProvider = { CancelledAssertion() }
        let base = "/api/v1/auth/mfa/passkeys/authentication/"
        CannedFeedURLProtocol.handlers[base + "options"] = (
            ApiFixtureLoader.data("native.auth.mfa.passkeys.options"), 200
        )
        model.startPasskey()
        await model.passkeyTask?.value
        XCTAssertEqual(model.errorMessage, .message(.nativeSwiftAuthPasskeyCancelled))
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(base + "verification"), 0)
        XCTAssertFalse(model.isLoading)
        CannedFeedURLProtocol.handlers["/api/v1/auth/mfa/totp/verification"] = (Data("{}".utf8), 200)
        CannedFeedURLProtocol.handlers["/api/v1/my/identity"] = (makeIdentityJSON(), 200)
        await model.submitCode()
        XCTAssertTrue(model.didSucceed)
    }

    private struct CancelledAssertion: FreshPasskeyAssertion {
        func assertion(options _: ReAuthPasskeyOptions) async throws -> DecodedJSONObject {
            throw ASAuthorizationError(.canceled)
        }
    }

    func testPasskeyExpiryAndUnavailableWindowLeaveCodeEntryAvailable() async {
        let model = makeViewModel()
        model.passkeyProvider = { nil }
        model.startPasskey()
        XCTAssertEqual(model.errorMessage, .message(.nativeSwiftAuthPasskeyWindowUnavailable))
        model.passkeyProvider = { TestAssertion() }
        CannedFeedURLProtocol.handlers["/api/v1/auth/mfa/passkeys/authentication/options"] = (
            ApiFixtureLoader.data("native.auth.mfa.passkeys.expired"), 401
        )
        model.startPasskey()
        await model.passkeyTask?.value
        XCTAssertEqual(model.errorMessage, .message(.sharedLoginAttemptExpired))
        XCTAssertFalse(model.isLoading)
        XCTAssertFalse(model.didSucceed)
    }

    func testInitialState() {
        let viewModel = makeViewModel()
        XCTAssertEqual(viewModel.code, "")
        XCTAssertFalse(viewModel.isLoading)
        XCTAssertNil(viewModel.errorMessage)
        XCTAssertFalse(viewModel.didSucceed)
    }

    func testSubmitCodeGuardsEmptyCode() async {
        let viewModel = makeViewModel()
        viewModel.code = ""
        await viewModel.submitCode()
        XCTAssertFalse(viewModel.didSucceed)
    }

    func testSubmitCodeSuccessSetsDone() async {
        CannedFeedURLProtocol.handlers["/api/v1/auth/mfa/totp/verification"] = (Data("{}".utf8), 200)
        CannedFeedURLProtocol.handlers["/api/v1/my/identity"] = (makeIdentityJSON(), 200)
        let viewModel = makeViewModel()
        viewModel.code = "123456"
        await viewModel.submitCode()
        XCTAssertTrue(viewModel.didSucceed)
        XCTAssertNil(viewModel.errorMessage)
    }

    func testOutageAndCooldownRecoveryOnBothSecondSteps() async throws {
        let base = "/api/v1/auth/mfa/passkeys/authentication/"
        CannedFeedURLProtocol.handlers[base + "options"] = (
            ApiFixtureLoader.data("native.auth.mfa.passkeys.options"), 200
        )
        let failures: [(Int?, UiMessageKey)] = [
            (nil, .extractedAuthLoginFormUnableToConnectPleaseTryAgainA2f03233),
            (429, .sharedRateLimitRetryLater),
            (503, .extractedCommunitiesPersonalEvalsUnavailable),
            (408, .extractedAuthLoginFormUnableToConnectPleaseTryAgainA2f03233)
        ]
        for (status, key) in failures {
            for passkey in [true, false] {
                let path = passkey ? base + "verification" : "/api/v1/auth/mfa/totp/verification"
                defer { CannedFeedURLProtocol.errors[path] = nil }
                CannedFeedURLProtocol.handlers[path] = status.map { (Data(#"{"message":"raw"}"#.utf8), $0) }
                CannedFeedURLProtocol.errors[path] = status == nil ? URLError(.notConnectedToInternet) : nil
                let model = makeViewModel()
                let view = MFAChallengeView(viewModel: model) {}
                if passkey {
                    model.passkeyProvider = { TestAssertion() }
                    try view.inspect().find(button: "Use a Passkey").tap()
                    await model.passkeyTask?.value
                } else {
                    model.code = "123456"
                    await model.submitCode()
                }
                XCTAssertFalse(model.didSucceed)
                XCTAssertFalse(model.isLoading)
                XCTAssertNoThrow(try view.inspect().find(text: UiMessages.string(key, locale: .current)))
            }
        }
    }

    func testChallengeUsesOnlyTheMatchingRecoveryMessage() async throws {
        let failures: [(String, UiMessageKey)] = [
            ("MFA_CODE_INVALID", .extractedAuthMfaStepInvalidVerificationCode4ed23ad3),
            ("LOGIN_ATTEMPT_EXPIRED", .sharedLoginAttemptExpired),
            ("PASSKEY_VERIFICATION_FAILED", .extractedAuthMfaStepUnableToVerifyPleaseTryAgainB7979b96),
            ("OTHER", .extractedAuthMfaStepUnableToVerifyPleaseTryAgainB7979b96)
        ]
        for (code, expected) in failures {
            let path = "/api/v1/auth/mfa/totp/verification"
            CannedFeedURLProtocol.handlers[path] = try (
                JSONSerialization.data(withJSONObject: ["code": code, "message": "Invalid verification code"]), 401
            )
            let model = makeViewModel()
            model.code = "123456"
            await model.submitCode()
            XCTAssertFalse(model.didSucceed)
            XCTAssertEqual(model.errorMessage, .message(expected))
            let screen = MFAChallengeView(viewModel: model) {}
            XCTAssertNoThrow(try screen.inspect().find(text: UiMessages.string(expected, locale: .current)))
        }
    }

    func testSubmitCodeErrorSetsErrorMessage() async {
        CannedFeedURLProtocol.handlers["/api/v1/auth/mfa/totp/verification"] = (Data("{}".utf8), 401)
        let viewModel = makeViewModel()
        viewModel.code = "000000"
        await viewModel.submitCode()
        XCTAssertFalse(viewModel.didSucceed)
        XCTAssertNotNil(viewModel.errorMessage)
    }
}

// MARK: - PostVoteTests

@MainActor
final class PostVoteTests: XCTestCase {
    override func setUp() {
        super.setUp()
        CannedFeedURLProtocol.handlers = [:]
        CannedFeedURLProtocol.capturedURLs = []
    }

    private func makeViewModel() -> PostsListViewModel {
        let config = AppConfig(baseURL: URL(string: "http://localhost:2999")!, turnstileSiteKey: "test-site-key")
        let apiClient = APIClient(
            config: config,
            cookieStorage: HTTPCookieStorage(),
            protocolClasses: [CannedFeedURLProtocol.self]
        )
        return PostsListViewModel(client: apiClient)
    }

    func testVoteUpAppliesOptimisticallyOnSuccess() async {
        CannedFeedURLProtocol.handlers["/api/v1/posts/p1/vote"] = (Data("{}".utf8), 204)
        let viewModel = makeViewModel()
        await viewModel.vote(postId: "p1", choice: .like)
        XCTAssertEqual(viewModel.myVotesByPostId["p1"], .like)
    }

    func testVoteDownAppliesOptimisticallyOnSuccess() async {
        CannedFeedURLProtocol.handlers["/api/v1/posts/p1/vote"] = (Data("{}".utf8), 204)
        let viewModel = makeViewModel()
        await viewModel.vote(postId: "p1", choice: .dislike)
        XCTAssertEqual(viewModel.myVotesByPostId["p1"], .dislike)
    }

    func testClearVoteOnSuccess() async {
        CannedFeedURLProtocol.handlers["/api/v1/posts/p1/vote"] = (Data("{}".utf8), 204)
        let viewModel = makeViewModel()
        await viewModel.vote(postId: "p1", choice: .like)
        CannedFeedURLProtocol.handlers["/api/v1/posts/p1/vote"] = (Data("{}".utf8), 204)
        await viewModel.vote(postId: "p1", choice: nil)
        XCTAssertNil(viewModel.myVotesByPostId["p1"])
    }

    func testVoteRollsBackOnError() async {
        CannedFeedURLProtocol.handlers["/api/v1/posts/p1/vote"] = (Data("{}".utf8), 500)
        let viewModel = makeViewModel()
        await viewModel.vote(postId: "p1", choice: .like)
        XCTAssertNil(viewModel.myVotesByPostId["p1"])
    }
}

// MARK: - FollowToggleTests

@MainActor
final class FollowToggleTests: XCTestCase {
    override func setUp() {
        super.setUp()
        CannedFeedURLProtocol.handlers = [:]
        CannedFeedURLProtocol.capturedURLs = []
    }

    private func makeViewModel() -> FriendsListViewModel {
        let config = AppConfig(baseURL: URL(string: "http://localhost:2999")!, turnstileSiteKey: "test-site-key")
        let apiClient = APIClient(
            config: config,
            cookieStorage: HTTPCookieStorage(),
            protocolClasses: [CannedFeedURLProtocol.self]
        )
        return FriendsListViewModel(client: apiClient, userId: "user-abc", config: config)
    }

    private func makeUsersPage(ids: [String]) -> Data {
        let users = ids.map { "{\"id\":\"\($0)\",\"username\":\"user_\($0)\",\"roles\":[]}" }
            .joined(separator: ",")
        return Data("""
        {"results":[\(users)],"page_info":{"has_next_page":false,"end_cursor":null,"start_cursor":null}}
        """.utf8)
    }

    func testFollowAddsToFollowingIds() async {
        CannedFeedURLProtocol.handlers["/api/v1/bookmarks/user/other-user/follow"] = (Data("{}".utf8), 200)
        let viewModel = makeViewModel()
        await viewModel.toggleFollow(userId: "other-user")
        XCTAssertTrue(viewModel.followingIds.contains("other-user"))
    }

    func testUnfollowRemovesFromFollowingIds() async {
        CannedFeedURLProtocol.handlers["/api/v1/users/user-abc/users/following"] = (
            makeUsersPage(ids: ["friend-1"]),
            200
        )
        CannedFeedURLProtocol.handlers["/api/v1/bookmarks/user/friend-1/follow"] = (Data("{}".utf8), 204)
        let viewModel = makeViewModel()
        await viewModel.load()
        XCTAssertTrue(viewModel.followingIds.contains("friend-1"))
        await viewModel.toggleFollow(userId: "friend-1")
        XCTAssertFalse(viewModel.followingIds.contains("friend-1"))
    }

    func testUnfollowRollsBackOnError() async {
        CannedFeedURLProtocol.handlers["/api/v1/users/user-abc/users/following"] = (
            makeUsersPage(ids: ["friend-1"]),
            200
        )
        CannedFeedURLProtocol.handlers["/api/v1/bookmarks/user/friend-1/follow"] = (Data("{}".utf8), 500)
        let viewModel = makeViewModel()
        await viewModel.load()
        XCTAssertTrue(viewModel.followingIds.contains("friend-1"))
        await viewModel.toggleFollow(userId: "friend-1")
        XCTAssertTrue(viewModel.followingIds.contains("friend-1"))
    }

    func testFollowRollsBackOnError() async {
        CannedFeedURLProtocol.handlers["/api/v1/bookmarks/user/other-user/follow"] = (Data("{}".utf8), 500)
        let viewModel = makeViewModel()
        await viewModel.toggleFollow(userId: "other-user")
        XCTAssertFalse(viewModel.followingIds.contains("other-user"))
    }

    func testFollowingIdsInitializedFromFollowingList() async {
        CannedFeedURLProtocol.handlers["/api/v1/users/user-abc/users/following"] = (
            makeUsersPage(ids: ["f1", "f2"]),
            200
        )
        let viewModel = makeViewModel()
        await viewModel.load()
        XCTAssertTrue(viewModel.followingIds.contains("f1"))
        XCTAssertTrue(viewModel.followingIds.contains("f2"))
    }
}

// MARK: - NotificationMarkReadTests

@MainActor
final class NotificationMarkReadTests: XCTestCase {
    override func setUp() {
        super.setUp()
        CannedFeedURLProtocol.handlers = [:]
        CannedFeedURLProtocol.capturedURLs = []
    }

    private func makeViewModel() -> NotificationsListViewModel {
        let config = AppConfig(baseURL: URL(string: "http://localhost:2999")!, turnstileSiteKey: "test-site-key")
        let apiClient = APIClient(
            config: config,
            cookieStorage: HTTPCookieStorage(),
            protocolClasses: [CannedFeedURLProtocol.self]
        )
        return NotificationsListViewModel(client: apiClient)
    }

    private func makeNotificationsPage(ids: [String]) -> Data {
        let items = ids.map { id in
            "\"\(id)\":{\"id\":\"\(id)\",\"user_id\":\"u1\",\"entity_type\":\"post\",\"post_id\":null,\"rss_feed_item_id\":null,\"actor_user_id\":null,\"community_id\":null,\"conversation_id\":null,\"moderation_report_id\":null,\"review_dispute_id\":null,\"user_warning_id\":null,\"copyright_notice_id\":null,\"household_id\":null,\"kind\":\"post_removed\",\"params\":{},\"sent_by_id\":null,\"moderation_appeal_id\":null,\"community_application_id\":null,\"copyright_notice_delivery_work_item_id\":null,\"top_post_id\":null,\"event_key\":null,\"target_path\":null,\"target_entity\":null,\"target_intent\":null,\"read_at\":null,\"created_at\":\"2024-01-01T00:00:00Z\",\"updated_at\":\"2024-01-01T00:00:00Z\",\"pushed_at\":null}"
        }.joined(separator: ",")
        let results = ids.map { "{\"id\":\"\($0)\",\"read_at\":null}" }.joined(separator: ",")
        return Data("""
        {"results":[\(results)],"page_info":{"has_next_page":false,"end_cursor":null},"notifications":{\(items)}}
        """.utf8)
    }

    func testMarkReadAddsToLocallyReadIds() async {
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications"] = (makeNotificationsPage(ids: ["n1"]), 200)
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications/n1"] = (Data("{}".utf8), 204)
        let viewModel = makeViewModel()
        await viewModel.load()
        await viewModel.markRead(notificationId: "n1")
        XCTAssertTrue(viewModel.locallyReadIds.contains("n1"))
    }

    func testMarkReadRollsBackOnError() async {
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications"] = (makeNotificationsPage(ids: ["n1"]), 200)
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications/n1"] = (Data("{}".utf8), 500)
        let viewModel = makeViewModel()
        await viewModel.load()
        await viewModel.markRead(notificationId: "n1")
        XCTAssertFalse(viewModel.locallyReadIds.contains("n1"))
    }

    func testMarkAllReadSetsAllItems() async {
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications"] = (
            makeNotificationsPage(ids: ["n1", "n2", "n3"]),
            200
        )
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications/read-all"] = (Data("{}".utf8), 204)
        let viewModel = makeViewModel()
        await viewModel.load()
        await viewModel.markAllRead()
        XCTAssertTrue(viewModel.locallyReadIds.contains("n1"))
        XCTAssertTrue(viewModel.locallyReadIds.contains("n2"))
        XCTAssertTrue(viewModel.locallyReadIds.contains("n3"))
    }

    func testMarkAllReadRollsBackWithoutStompingPreexistingReads() async {
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications"] = (
            makeNotificationsPage(ids: ["n1", "n2"]),
            200
        )
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications/n1"] = (Data("{}".utf8), 204)
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications/read-all"] = (Data("{}".utf8), 500)
        let viewModel = makeViewModel()
        await viewModel.load()
        await viewModel.markRead(notificationId: "n1")
        XCTAssertTrue(viewModel.locallyReadIds.contains("n1"))
        await viewModel.markAllRead()
        // markAllRead failed, but n1 was already read — rollback must not clear it
        XCTAssertTrue(viewModel.locallyReadIds.contains("n1"))
        XCTAssertFalse(viewModel.locallyReadIds.contains("n2"))
    }

    func testResetClearsLocallyReadIds() async {
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications"] = (makeNotificationsPage(ids: ["n1"]), 200)
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications/n1"] = (Data("{}".utf8), 204)
        let viewModel = makeViewModel()
        await viewModel.load()
        await viewModel.markRead(notificationId: "n1")
        viewModel.reset()
        XCTAssertTrue(viewModel.locallyReadIds.isEmpty)
    }
}

// MARK: - ProfileEditTests

@MainActor
final class ProfileEditTests: XCTestCase {
    override func setUp() {
        super.setUp()
        CannedFeedURLProtocol.handlers = [:]
        CannedFeedURLProtocol.capturedURLs = []
    }

    private func makeViewModel() -> ProfileViewModel {
        let config = AppConfig(baseURL: URL(string: "http://localhost:2999")!, turnstileSiteKey: "test-site-key")
        let cookieStorage = HTTPCookieStorage()
        let apiClient = APIClient(
            config: config,
            cookieStorage: cookieStorage,
            protocolClasses: [CannedFeedURLProtocol.self]
        )
        let sessionManager = SessionManager(client: apiClient)
        return ProfileViewModel(client: apiClient, config: config, sessionManager: sessionManager)
    }

    private func makeProfileJSON(bio: String) -> Data {
        Data(#"{"profile":{"id":"user-1","markdown":"\#(bio)"}}"#.utf8)
    }

    func testUpdateBioSuccessUpdatesLocalBio() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/my/profile"] = (makeProfileJSON(bio: "New bio"), 200)
        let viewModel = makeViewModel()
        try await viewModel.updateBio("New bio")
        XCTAssertEqual(viewModel.bio, "New bio")
    }

    func testUpdateBioEmptyMarkdownSetsBioToNil() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/my/profile"] = (makeProfileJSON(bio: ""), 200)
        let viewModel = makeViewModel()
        try await viewModel.updateBio("")
        XCTAssertNil(viewModel.bio)
    }

    func testUpdateBioServerErrorThrows() async {
        CannedFeedURLProtocol.handlers["/api/v1/my/profile"] = (Data("{}".utf8), 422)
        let viewModel = makeViewModel()
        do {
            try await viewModel.updateBio("bio text")
            XCTFail("Expected an error to be thrown")
        } catch {
            XCTAssertNotNil(error)
        }
    }

    func testIsLoadedFalseWhenIdle() {
        let viewModel = makeViewModel()
        XCTAssertFalse(viewModel.isLoaded)
    }
}
