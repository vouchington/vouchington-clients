import Foundation
@testable import VouchaAuth
@testable import VouchaFeatures
import VouchaLocalization
import VouchaModels
import XCTest

@MainActor
final class CommunityViewModelTests: NativeRouteSurfaceViewModelTestCase {
    private var provider: StubAppAttestProvider!
    private var keyStore: AppAttestKeyStore!

    override func setUp() {
        super.setUp()
        provider = StubAppAttestProvider()
        keyStore = AppAttestKeyStore(serviceName: "ai.voucha.test.community.\(UUID().uuidString)")
        CannedFeedURLProtocol.handlers["/api/v1/app-attestation/challenge"] =
            (Data(#"{"challengeId":"chal-1","challenge":"nonce-abc"}"#.utf8), 200)
        CannedFeedURLProtocol.handlers["/api/v1/app-attestation/attest"] = (Data("{}".utf8), 200)
    }

    override func tearDown() {
        keyStore.clear()
        super.tearDown()
    }

    func testBrowseSearchLoadsCommunities() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/communities"] = (
            Data(
                """
                {
                  "results": [{ "id": "community-1" }],
                  "page_info": { "has_next_page": false, "end_cursor": null },
                  "communities": {
                    "community-1": {
                      "id": "community-1",
                      "name": "Native Builders",
                      "slug": "native-builders",
                      "markdown": "SwiftUI community",
                      "visibility": "public",
                      "member_roster_visibility": "public",
                      "list_type": null,
                      "member_invites_allowed_at": null,
                      "post_approval_required_at": null,
                      "should_allow_review_posts": true,
                      "should_allow_experience_posts": true,
                      "trusted_at": null,
                      "profile_image_id": "profile-1",
                      "banner_image_id": "banner-1",
                      "profile_image_placement": { "image_id": "profile-1", "placement_id": "community-profile", "placement_revision": 3 },
                      "banner_image_placement": { "image_id": "banner-1", "placement_id": "community-banner", "placement_revision": 4 },
                      "created_by_id": "user-1",
                      "created_at": "2026-01-01T00:00:00Z",
                      "updated_at": "2026-01-01T00:00:00Z",
                      "deleted_at": null,
                      "deleted_by_id": null,
                      "archived_at": null,
                      "archived_by_id": null,
                      "default_language": null,
                      "lingua_rs_detected_language": null,
                      "rules_markdown": null
                    }
                  },
                  "community_metrics": {
                    "community-1": {
                      "id": "community-1",
                      "member_count": 7,
                      "post_count": 2,
                      "list_item_count": 3,
                      "proxy_follow_count": 0,
                      "proxy_mute_count": 0,
                      "virtual_subscription_count": 0
                    }
                  }
                }
                """.utf8
            ),
            200
        )
        let viewModel = try CommunityBrowseViewModel(client: makeClient())
        let decoder = JSONDecoder()
        decoder.keyDecodingStrategy = .convertFromSnakeCase
        let expectedPlacement = try decoder.decode(
            ImagePlacement.self,
            from: Data(
                #"{"image_id":"profile-1","placement_id":"community-profile","placement_revision":3}"#.utf8
            )
        )

        await viewModel.search(query: "native")

        XCTAssertEqual(viewModel.rows, [
            CommunityBrowseItem(
                id: "community-1",
                title: "Native Builders",
                detail: "SwiftUI community",
                metrics: .count(7, item: "member"),
                profileImagePlacement: expectedPlacement
            )
        ])
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.first?.query, "limit=25&q=native&sort=discovery")
    }

    func testCreateUsesAppAttestHeadersInsteadOfTurnstile() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/communities"] = (makeCommunityResponse(), 201)
        let viewModel = try makeCreateViewModel()
        viewModel.name = "Native Builders Community"
        viewModel.slug = "native-builders"
        viewModel.markdown = "SwiftUI community"

        XCTAssertTrue(viewModel.canCreate)

        await viewModel.create()

        XCTAssertEqual(viewModel.createdCommunitySlug, "native-builders")
        XCTAssertNil(viewModel.turnstileToken)
        XCTAssertTrue(CannedFeedURLProtocol.capturedURLs.contains { $0.path == "/api/v1/communities" })
        XCTAssertFalse(CannedFeedURLProtocol.capturedBodies.compactMap(\.self)
            .contains { $0.contains("cf_turnstile_response") })
        XCTAssertEqual(viewModel.state, .loaded)
    }

    func testCreateRequiresTurnstileWhenAppAttestIsUnsupported() async throws {
        provider.isSupported = false
        let viewModel = try makeCreateViewModel()
        viewModel.name = "Native Builders Community"

        XCTAssertFalse(viewModel.canCreate)

        await viewModel.create()

        XCTAssertEqual(viewModel.state, .requiredTurnstile)
        XCTAssertTrue(CannedFeedURLProtocol.capturedURLs.isEmpty)
    }

    func testOrdinaryDetailReloadCanFollowReassignedSlugWithoutApplicationDraft() async throws {
        registerDetailFixtures()
        let model = try CommunityDetailViewModel(client: makeClient(), slug: "builders")
        await model.load()
        XCTAssertEqual(model.communityDetail?.community.id, "community-1")
        let path = "/api/v1/communities/builders"
        let data = try XCTUnwrap(CannedFeedURLProtocol.handlers[path]?.0)
        let updated = String(decoding: data, as: UTF8.self).replacingOccurrences(of: "community-1", with: "community-2")
        CannedFeedURLProtocol.handlers[path] = (Data(updated.utf8), 200)
        await model.load()
        XCTAssertEqual(model.communityDetail?.community.id, "community-2")
        XCTAssertFalse(model.applicationRecipientChanged)
    }

    func testDetailActionsCallCommunityEndpoints() async throws {
        registerDetailFixtures(membershipRole: "owner")
        let invitePath = "/api/v1/communities/builders/invites"
        CannedFeedURLProtocol.requestHandlers["POST \(invitePath)"] = (inviteResponse(code: "fresh-code"), 200)
        CannedFeedURLProtocol.requestHandlers["GET \(invitePath)"] = (inviteListResponse(), 200)
        let viewModel = try CommunityDetailViewModel(client: makeClient(), slug: "builders")

        await viewModel.load()
        await viewModel.join()
        await viewModel.leave()
        await viewModel.archive()
        await viewModel.unarchive()
        viewModel.selectedTab = .applications
        viewModel.applicationMessage = "Let me in"
        await viewModel.apply()
        viewModel.selectedTab = .invites
        XCTAssertTrue(viewModel.visibleTabs.contains(.invites))
        viewModel.inviteRecipient = "alice"
        await viewModel.invite()
        XCTAssertEqual(viewModel.oneTimeInviteCode, "fresh-code")
        await viewModel.load()
        XCTAssertNil(viewModel.oneTimeInviteCode)
        XCTAssertNil(viewModel.oneTimeInviteLink)
        viewModel.inviteRecipient = "bob"
        await viewModel.invite()
        XCTAssertEqual(viewModel.oneTimeInviteCode, "fresh-code")
        viewModel.selectedTab = .posts
        XCTAssertNil(viewModel.oneTimeInviteCode)
        viewModel.dismissInviteCode()
        XCTAssertNil(viewModel.oneTimeInviteCode)

        XCTAssertEqual(
            CannedFeedURLProtocol.capturedMethods.filter { $0 == "POST" }.count,
            4
        )
        XCTAssertTrue(CannedFeedURLProtocol.capturedURLs.contains { $0.path == "/api/v1/communities/builders/members" })
        XCTAssertTrue(CannedFeedURLProtocol.capturedURLs
            .contains { $0.path == "/api/v1/communities/builders/applications" })
        XCTAssertTrue(CannedFeedURLProtocol.capturedURLs.contains { $0.path == "/api/v1/communities/builders/invites" })
        XCTAssertTrue(CannedFeedURLProtocol.capturedBodies.contains { $0?.contains(#""archive":true"#) == true })
        XCTAssertTrue(CannedFeedURLProtocol.capturedBodies.contains { $0?.contains(#""archive":false"#) == true })
    }

    func testInvitePublishesCodeBeforeRefreshAndSerializesSubmissions() async throws {
        registerDetailFixtures(membershipRole: "owner")
        let invitePath = "/api/v1/communities/builders/invites"
        let communityPath = "/api/v1/communities/builders"
        CannedFeedURLProtocol.requestHandlers["POST \(invitePath)"] = (inviteResponse(code: "one-time-code"), 201)
        CannedFeedURLProtocol.suspendResponse(path: invitePath)
        CannedFeedURLProtocol.suspendResponse(path: communityPath)
        defer {
            CannedFeedURLProtocol.releaseResponse(path: invitePath)
            CannedFeedURLProtocol.releaseResponse(path: communityPath)
        }

        let viewModel = try CommunityDetailViewModel(client: makeClient(), slug: "builders", initialTab: .invites)
        viewModel.inviteRecipient = "alice"
        let invitePost = CannedFeedURLProtocol.requestBarrier(path: invitePath, method: "POST")
        let communityRefresh = CannedFeedURLProtocol.requestBarrier(path: communityPath, method: "GET")
        let firstSubmission = Task { await viewModel.invite() }

        _ = try await invitePost.wait()
        XCTAssertTrue(viewModel.isSubmittingInvite)
        let duplicateReturned = expectation(description: "duplicate invite submission is rejected")
        let duplicateSubmission = Task {
            await viewModel.invite()
            duplicateReturned.fulfill()
        }
        await fulfillment(of: [duplicateReturned], timeout: 1)
        XCTAssertEqual(CannedFeedURLProtocol.capturedRequests.filter { $0.method == "POST" }.count, 1)

        CannedFeedURLProtocol.releaseResponse(path: invitePath)
        _ = try await communityRefresh.wait()
        XCTAssertEqual(viewModel.oneTimeInviteCode, "one-time-code")
        XCTAssertTrue(viewModel.isSubmittingInvite)
        let surface = CommunityWorkspaceSurface(viewModel: viewModel)
        let link = "http://localhost:2999/communities/invite/one-time-code"
        XCTAssertEqual(try surface.inspect().find(text: link).string(), link)
        XCTAssertNoThrow(try surface.inspect().find(text: "Copy this invite link now. You won’t see it again."))
        let controls = CommunityTabControls(viewModel: viewModel, isSignedIn: true, showSignIn: {})
        XCTAssertTrue(try controls.inspect().find(button: "Invite").isDisabled())

        CannedFeedURLProtocol.releaseResponse(path: communityPath)
        await firstSubmission.value
        await duplicateSubmission.value
        XCTAssertEqual(viewModel.oneTimeInviteCode, "one-time-code")
        XCTAssertFalse(viewModel.isSubmittingInvite)
        XCTAssertEqual(CannedFeedURLProtocol.capturedRequests.filter { $0.method == "POST" }.count, 1)
    }

    func testInviteCodeSurvivesRefreshFailure() async throws {
        registerDetailFixtures()
        let invitePath = "/api/v1/communities/builders/invites"
        CannedFeedURLProtocol.requestHandlers["POST \(invitePath)"] = (inviteResponse(code: "one-time-code"), 201)
        CannedFeedURLProtocol.errors["/api/v1/communities/builders"] = URLError(.notConnectedToInternet)
        let viewModel = try CommunityDetailViewModel(client: makeClient(), slug: "builders", initialTab: .invites)
        viewModel.inviteRecipient = "alice"

        await viewModel.invite()

        XCTAssertEqual(viewModel.oneTimeInviteCode, "one-time-code")
        XCTAssertFalse(viewModel.isSubmittingInvite)
    }

    func testApplicationQuestionsRequireAnswersBeforeApply() async throws {
        registerDetailFixtures()
        CannedFeedURLProtocol.queuedHandlers["/api/v1/communities/builders/applications"] = [
            (makeApplicationsResponse(), 200, 0),
            (Data("{}".utf8), 200, 0),
            (makeApplicationsResponse(), 200, 0)
        ]
        CannedFeedURLProtocol.handlers["/api/v1/communities/community-1/application-questions"] = (
            makeApplicationQuestionsResponse(),
            200
        )
        let viewModel = try CommunityDetailViewModel(
            client: makeClient(),
            slug: "builders",
            initialTab: .applications,
            isApplicationFormRoute: true
        )

        await viewModel.load()

        XCTAssertEqual(viewModel.applicationQuestions.map(\.id), ["question-1"])

        let requestCountBeforeMissingAnswer = CannedFeedURLProtocol.capturedURLs.count
        await viewModel.apply()

        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.count, requestCountBeforeMissingAnswer)
        XCTAssertEqual(
            viewModel.state,
            .error(UiMessage(.nativeSwiftCommunityStatusApplicationAnswersMissing))
        )

        viewModel.applicationAnswers["question-1"] = .string("Because SwiftUI")
        viewModel.applicationMessage = "Let me in"
        await viewModel.apply()

        XCTAssertTrue(CannedFeedURLProtocol.capturedURLs
            .contains { $0.path == "/api/v1/communities/builders/applications" })
        XCTAssertTrue(CannedFeedURLProtocol.capturedBodies
            .contains { $0?.contains(#""question-1":"Because SwiftUI""#) == true })
        XCTAssertTrue(CannedFeedURLProtocol.capturedBodies
            .contains { $0?.contains(#""community_id":"community-1""#) == true })
        XCTAssertTrue(viewModel.applicationAnswers.isEmpty)
        XCTAssertEqual(viewModel.applicationMessage, "")
    }

    func testApplyRouteLoadsPreviewAndQuestionsWithoutModeratorRows() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/communities/builders"] = (
            Data(#"{"application":{"id":"community-1","name":"Builders"}}"#.utf8), 200
        )
        CannedFeedURLProtocol.handlers["/api/v1/communities/community-1/application-questions"] = (
            makeApplicationQuestionsResponse(),
            200
        )
        let viewModel = try CommunityDetailViewModel(
            client: makeClient(),
            slug: "builders",
            initialTab: .applications,
            isApplicationFormRoute: true
        )

        await viewModel.load()

        XCTAssertEqual(viewModel.applicationQuestions.map(\.id), ["question-1"])
        XCTAssertEqual(viewModel.summary.rows, [])
        XCTAssertEqual(
            CannedFeedURLProtocol.capturedURLs.map(\.path),
            ["/api/v1/communities/builders", "/api/v1/communities/community-1/application-questions"]
        )
    }

    func testApplicationAnswersKeepCheckboxAndMultiSelectTypes() async throws {
        registerDetailFixtures()
        CannedFeedURLProtocol.queuedHandlers["/api/v1/communities/builders/applications"] = [
            (makeApplicationsResponse(), 200, 0),
            (Data("{}".utf8), 200, 0),
            (makeApplicationsResponse(), 200, 0)
        ]
        CannedFeedURLProtocol.handlers["/api/v1/communities/builders/application-questions"] = (
            Data(
                """
                {
                  "questions": [
                    {
                      "id": "question-checkbox",
                      "community_id": "community-1",
                      "question": "Agree?",
                      "field_type": "checkbox",
                      "options": null,
                      "order_index": 0,
                      "is_required": true,
                      "created_at": "2026-01-01T00:00:00Z",
                      "deleted_at": null
                    },
                    {
                      "id": "question-multi",
                      "community_id": "community-1",
                      "question": "Platforms?",
                      "field_type": "multi_select",
                      "options": ["swift", "ios"],
                      "order_index": 1,
                      "is_required": true,
                      "created_at": "2026-01-01T00:00:00Z",
                      "deleted_at": null
                    }
                  ]
                }
                """.utf8
            ),
            200
        )
        let viewModel = try CommunityDetailViewModel(
            client: makeClient(),
            slug: "builders",
            initialTab: .applications
        )

        await viewModel.load()
        viewModel.applicationAnswers["question-checkbox"] = .bool(true)
        viewModel.applicationAnswers["question-multi"] = .array([.string("swift"), .string("ios")])
        await viewModel.apply()

        XCTAssertTrue(CannedFeedURLProtocol.capturedBodies
            .contains { $0?.contains(#""question-checkbox":true"#) == true })
        XCTAssertTrue(CannedFeedURLProtocol.capturedBodies
            .contains { $0?.contains(#""question-multi":["swift","ios"]"#) == true })
    }

    func testInviteRedemptionCallsInviteRedemptionEndpoint() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/communities/invite-redemptions"] = (inviteResponse(), 200)
        let viewModel = try CommunityInviteRedemptionViewModel(client: makeClient(), code: "code-123")

        await viewModel.redeem()

        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["POST"])
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.first?.path, "/api/v1/communities/invite-redemptions")
        XCTAssertEqual(CannedFeedURLProtocol.capturedBodies.first ?? nil, #"{"code":"code-123"}"#)
        XCTAssertEqual(viewModel.statusMessage, UiMessage(.nativeSwiftCommunityStatusInviteRedeemed))
        XCTAssertEqual(viewModel.state, .loaded)
    }

    private func makeCreateViewModel() throws -> CommunityCreateViewModel {
        let client = try makeClient()
        let service = AppAttestationService(client: client, provider: provider, keyStore: keyStore)
        return CommunityCreateViewModel(client: client, appAttestationService: service)
    }

    private func makeCommunityResponse() -> Data {
        Data(
            """
            {
              "community": {
                "id": "community-1",
                "name": "Native Builders",
                "slug": "native-builders",
                "markdown": "SwiftUI community",
                "visibility": "public",
                "member_roster_visibility": "public",
                "list_type": null,
                "member_invites_allowed_at": null,
                "post_approval_required_at": null,
                "should_allow_review_posts": true,
                "should_allow_experience_posts": true,
                "trusted_at": null,
                "profile_image_id": null,
                "banner_image_id": null,
                "created_by_id": "user-1",
                "created_at": "2026-01-01T00:00:00Z",
                "updated_at": "2026-01-01T00:00:00Z",
                "deleted_at": null,
                "deleted_by_id": null,
                "archived_at": null,
                "archived_by_id": null,
                "default_language": null,
                "lingua_rs_detected_language": null,
                "rules_markdown": null
              },
              "community_metrics": {
                "id": "community-1",
                "member_count": 1,
                "post_count": 0,
                "list_item_count": 0,
                "proxy_follow_count": 0,
                "proxy_mute_count": 0,
                "virtual_subscription_count": 0
              },
              "membership": null,
              "has_pending_application": false
            }
            """.utf8
        )
    }

    private func makeApplicationsResponse() -> Data {
        Data(
            """
            {
              "results": [],
              "page_info": { "has_next_page": false, "end_cursor": null },
              "community_application_summaries": {},
              "users": {}
            }
            """.utf8
        )
    }

    private func makeApplicationQuestionsResponse() -> Data {
        Data(
            """
            {
              "questions": [
                {
                  "id": "question-1",
                  "community_id": "community-1",
                  "question": "Why join?",
                  "field_type": "short_text",
                  "options": null,
                  "order_index": 0,
                  "is_required": true,
                  "created_at": "2026-01-01T00:00:00Z",
                  "updated_at": "2026-01-01T00:00:00Z",
                  "deleted_at": null
                }
              ]
            }
            """.utf8
        )
    }

}
