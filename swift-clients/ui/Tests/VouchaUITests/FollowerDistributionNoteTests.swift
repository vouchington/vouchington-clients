import Foundation
import SwiftUI
import ViewInspector
@testable import VouchaAPI
import VouchaAuth
@testable import VouchaFeatures
import VouchaModels
import VouchaTestSupport
import XCTest

@MainActor
final class FollowerDistributionNoteTests: NativeRouteSurfaceViewModelTestCase {
    private let path = "/api/v1/posts/p/shares"
    private let withdrawal = "/api/v1/shares/01900000-0000-7000-8000-000000000501"

    private func model() throws -> FollowerDistributionViewModel {
        CannedFeedURLProtocol.handlers["/api/v1/content-limits"] = (
            ApiFixtureLoader.data("native.content-limits.default"),
            200
        )
        CannedFeedURLProtocol.handlers[path] = (ApiFixtureLoader.data("native.posts.followers.share"), 202)
        return try FollowerDistributionViewModel(client: makeClient(), currentUserId: "me", target: .post("p"))
    }

    private struct MountedActions: View {
        let actions: FollowerDistributionActions
        let session: SessionManager

        var body: some View {
            actions.environment(\.retainedAccountEpoch, session.retainedAccountEpoch)
        }
    }

    func testMountedActionsAcceptAFreshSendAfterCleanupFailure() async throws {
        let client = try makeClient()
        let session = SessionManager(client: client)
        let member = try JSONDecoder.vouchaFixtureDecoder.decode(
            PrivateUser.self, from: PrivateUserTestFixture.userData(id: "me")
        )
        session.synchronize(with: member)
        session.setBeforeSignOut { _ in throw URLError(.cancelled) }
        let actions = FollowerDistributionActions(client: client, currentUserId: "me", target: .post("p"))
        let host = MountedActions(actions: actions, session: session)
        let send = "/api/v1/posts/p/sends"
        CannedFeedURLProtocol.handlers[path] = (ApiFixtureLoader.data("native.posts.followers.share"), 202)
        CannedFeedURLProtocol.handlers[send] = (ApiFixtureLoader.data("native.posts.followers.share"), 202)
        try await ViewHosting.host(host) {
            let vm = try host.inspect().find(FollowerDistributionActions.self).actualView().viewModel
            let accepted = await vm.share()
            XCTAssertTrue(accepted)
            await session.signOut()
            let retained = try XCTUnwrap(session.retainedAccountEpoch)
            let deadline = ContinuousClock.now.advanced(by: .seconds(2))
            while vm.sessionEpoch != retained, ContinuousClock.now < deadline {
                try await Task.sleep(for: .milliseconds(10))
            }
            XCTAssertEqual(vm.sessionEpoch, retained)
            XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(send), 0)
            let sent = await vm.send()
            XCTAssertTrue(sent)
            XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(send), 1)
            XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 1)
        }
    }

    func testCleanupFailureAllowsNewActionsOnlyForTheRetainedAccount() async throws {
        let vm = try model()
        let session = SessionManager(client: vm.client)
        let member = try JSONDecoder.vouchaFixtureDecoder.decode(
            PrivateUser.self, from: PrivateUserTestFixture.userData(id: "me")
        )
        session.synchronize(with: member)
        let other = FollowerDistributionViewModel(client: vm.client, currentUserId: "other", target: .post("p"))
        let shared = await vm.share()
        XCTAssertTrue(shared)
        session.setBeforeSignOut { _ in throw URLError(.cancelled) }
        await session.signOut()
        XCTAssertFalse(vm.canSend)
        let epoch = try XCTUnwrap(session.retainedAccountEpoch)
        XCTAssertFalse(other.resumeAfterFailedSignOut(epoch))
        XCTAssertTrue(vm.resumeAfterFailedSignOut(epoch))
        XCTAssertTrue(vm.canSend)
        XCTAssertFalse(vm.resumeAfterFailedSignOut(epoch))
        CannedFeedURLProtocol.handlers[withdrawal] = (Data(), 204)
        let removed = await vm.withdraw()
        XCTAssertTrue(removed)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 1)
    }

    func testNotesUseRuntimeScalarLimitAndOnlyAcceptedShareCanBeWithdrawn() async throws {
        let vm = try model()
        vm.note = "  🐈  "
        XCTAssertFalse(vm.canSend)
        await vm.loadRecipientLimit()
        let limit = try XCTUnwrap(vm.noteLimit)
        vm.note = String(repeating: "🐈", count: limit)
        XCTAssertTrue(vm.canSend)
        vm.note += "\u{0301}"
        XCTAssertFalse(vm.canSend)
        let tooLong = await vm.share(withNote: true)
        XCTAssertFalse(tooLong)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 0)
        vm.note = "  hello  "
        CannedFeedURLProtocol.queuedHandlers[path] = [
            (Data("{}".utf8), 422, 0), (ApiFixtureLoader.data("native.posts.followers.share"), 202, 0)
        ]
        let rejected = await vm.share(withNote: true)
        XCTAssertFalse(rejected)
        XCTAssertNil(vm.shareId)
        XCTAssertNotNil(vm.error)
        XCTAssertEqual(vm.trimmedNote, "hello")
        let accepted = await vm.share(withNote: true)
        XCTAssertTrue(accepted)
        XCTAssertNil(vm.error)
        XCTAssertEqual(CannedFeedURLProtocol.capturedBodies.last ?? nil, #"{"note":"hello"}"#)
        vm.resetSendSheet()
        XCTAssertEqual(vm.note, "")
        CannedFeedURLProtocol.queuedHandlers[withdrawal] = [(Data("{}".utf8), 403, 0), (Data(), 204, 0)]
        let refused = await vm.withdraw()
        XCTAssertFalse(refused)
        XCTAssertNotNil(vm.shareId)
        let removed = await vm.withdraw()
        XCTAssertTrue(removed)
        XCTAssertNil(vm.shareId)
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods.last, "DELETE")
    }

    func testSendNoteDoesNotCreateDeleteShareActionAndAccountChangeDropsDraft() async throws {
        let vm = try model()
        await vm.loadRecipientLimit()
        vm.note = "For you"
        CannedFeedURLProtocol.handlers["/api/v1/posts/p/sends"] = (
            ApiFixtureLoader.data("native.posts.followers.share"),
            202
        )
        let sent = await vm.send()
        XCTAssertTrue(sent)
        XCTAssertTrue(CannedFeedURLProtocol.capturedBodies.last??.contains("For you") == true)
        XCTAssertNil(vm.shareId)
        vm.replaceContext(currentUserId: nil, target: .post("p"))
        XCTAssertNil(vm.trimmedNote)
        XCTAssertFalse(vm.canSend)
        let shared = await vm.share()
        XCTAssertFalse(shared)
    }

    func testCancelIsUnavailableUntilShareOrSendReturns() async throws {
        for sharing in [true, false] {
            let vm = try model()
            await vm.loadRecipientLimit()
            vm.note = "Hello"
            let endpoint = sharing ? path : "/api/v1/posts/p/sends"
            CannedFeedURLProtocol.handlers[endpoint] = (Data("{}".utf8), 422)
            CannedFeedURLProtocol.suspendResponse(path: endpoint)
            defer { CannedFeedURLProtocol.releaseResponse(path: endpoint) }
            let barrier = CannedFeedURLProtocol.requestBarrier(path: endpoint, method: "POST")
            let sheet = sharing
                ? AnyView(ShareNoteSheet(viewModel: vm, withNote: true))
                : AnyView(FollowerDistributionSendSheet(viewModel: vm))
            let localized = sheet.environment(\.locale, Locale(identifier: "en"))
            let pending = Task {
                if sharing { return await vm.share(withNote: true) }
                return await vm.send()
            }
            _ = try await barrier.wait()
            XCTAssertTrue(try localized.inspect().find(button: "Cancel").isDisabled())
            CannedFeedURLProtocol.releaseResponse(path: endpoint)
            let accepted = await pending.value
            XCTAssertFalse(accepted)
            XCTAssertFalse(try localized.inspect().find(button: "Cancel").isDisabled())
            XCTAssertEqual(vm.note, "Hello")
        }
    }

    func testChangedAudienceRequiresNewConfirmationAndFailureClearsIt() async throws {
        let vm = try model()
        let identity = "/api/v1/my/identity"
        let followers = PrivateUserTestFixture.identityEnvelope(id: "me", overrides: ["shares_visibility": "followers"])
        let everyone = PrivateUserTestFixture.identityEnvelope(id: "me", overrides: ["shares_visibility": "everyone"])
        CannedFeedURLProtocol.queuedHandlers[identity] = [
            (followers, 200, 0), (everyone, 200, 0), (Data(), 503, 0),
            (PrivateUserTestFixture.identityEnvelope(id: "other"), 200, 0), (everyone, 200, 0), (everyone, 200, 0)
        ]
        vm.note = "My note"
        vm.noteLimit = 25
        await vm.checkAudience()
        XCTAssertEqual(vm.verifiedAudience?.audience, .followers)
        let changed = await vm.confirmShare(withNote: true)
        XCTAssertFalse(changed)
        XCTAssertEqual(vm.verifiedAudience?.audience, .everyone)
        let failed = await vm.confirmShare(withNote: true)
        XCTAssertFalse(failed)
        XCTAssertNil(vm.verifiedAudience)
        XCTAssertEqual(vm.note, "My note")
        await vm.checkAudience()
        XCTAssertNil(vm.verifiedAudience)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 0)
        await vm.checkAudience()
        let confirmed = await vm.confirmShare(withNote: true)
        XCTAssertTrue(confirmed)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 1)
    }

    func testRenderedShareNoteShowsProfileAudienceAndDisablesOverLimitSubmission() throws {
        let vm = try model()
        vm.noteLimit = 2
        vm.verifiedAudience = ProfileShareAudience(userId: "me", audience: .followers)
        let sheet = ShareNoteSheet(viewModel: vm, withNote: true).environment(\.locale, Locale(identifier: "en"))
        XCTAssertNoThrow(try sheet.inspect().find(text: "On your profile: Followers"))
        try sheet.inspect().find(ViewType.TextField.self).setInput("abc")
        XCTAssertNoThrow(try sheet.inspect().find(text: "3/2"))
        XCTAssertTrue(try sheet.inspect().find(button: "Share with followers").isDisabled())
        vm.note = "ok"
        XCTAssertFalse(try sheet.inspect().find(button: "Share with followers").isDisabled())
    }
}
