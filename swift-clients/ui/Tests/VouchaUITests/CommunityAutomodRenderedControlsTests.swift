import Foundation
import Observation
import ViewInspector
@testable import VouchaFeatures
import VouchaModels
import XCTest

@MainActor
final class CommunityAutomodRenderedControlsTests: NativeRouteSurfaceViewModelTestCase {
    func testFlagCardsShowExplicitReasonOrAutomodFallbackBeforeDismiss() async throws {
        let fixture = ApiFixtureLoader.data("native.communities.moderation-queue.automod-flag.page-1")
        var response = try XCTUnwrap(JSONSerialization.jsonObject(with: fixture) as? [String: Any])
        let original = try XCTUnwrap((response["entries"] as? [[String: Any]])?.first)
        var explicitReason = original
        explicitReason["id"] = "00000000-0000-7000-8000-000000000903"
        explicitReason["reason"] = "Moderator review reason"
        explicitReason["flagged_reason"] = "Superseded automod reason"
        var fallbackReason = original
        fallbackReason["id"] = "00000000-0000-7000-8000-000000000904"
        fallbackReason["reason"] = NSNull()
        fallbackReason["flagged_reason"] = "Automod rule matched"
        response["entries"] = [explicitReason, fallbackReason]
        CannedFeedURLProtocol.handlers["/api/v1/communities/test-community/moderation-queue"] = try (
            JSONSerialization.data(withJSONObject: response), 200
        )

        let model = try makeModel()
        await model.loadNextPage()
        let view = CommunityAutomodWorkspaceView(viewModel: model)
        try await ViewHosting.host(view) {
            XCTAssertNoThrow(try view.inspect().find(text: "Moderator review reason"))
            XCTAssertNoThrow(try view.inspect().find(text: "Automod rule matched"))
            XCTAssertThrowsError(try view.inspect().find(text: "Superseded automod reason"))
            XCTAssertNoThrow(try view.inspect().find(button: "Dismiss"))
        }
    }

    func testRenderedFlagNavigatesNativelyAndDisablesDismissUntilResponse() async throws {
        let queuePath = "/api/v1/communities/test-community/moderation-queue"
        CannedFeedURLProtocol.handlers[queuePath] = (
            ApiFixtureLoader.data("native.communities.moderation-queue.automod-flag.page-1"), 200
        )
        let model = try makeModel()
        await model.loadNextPage()
        let entry = try XCTUnwrap(model.pagination.items.first)
        let postId = try XCTUnwrap(entry.automodFlagPostId)
        let path = "/api/v1/communities/test-community/posts/\(postId)/automod-flag/dismissal"
        CannedFeedURLProtocol.handlers[path] = (Data(), 204)
        CannedFeedURLProtocol.handlers[queuePath] = (
            ApiFixtureLoader.data("native.communities.moderation-queue.automod-flag.page-2"), 200
        )
        CannedFeedURLProtocol.suspendResponse(path: path)
        defer { CannedFeedURLProtocol.releaseResponse(path: path) }
        var navigatedPaths: [String] = []
        let view = CommunityAutomodWorkspaceView(viewModel: model, onNavigate: { navigatedPaths.append($0) })
        try await ViewHosting.host(view) {
            try view.inspect().find(button: "Flagged post").tap()
            XCTAssertEqual(navigatedPaths, ["/discussion/flagged-post"])
            let barrier = CannedFeedURLProtocol.requestBarrier(path: path, method: "POST")
            try view.inspect().find(button: "Dismiss").tap()
            _ = try await barrier.wait()
            XCTAssertTrue(try view.inspect().find(button: "Dismiss").isDisabled())
            XCTAssertNoThrow(try view.inspect().find(text: "Flagged post"))
            CannedFeedURLProtocol.releaseResponse(path: path)
            await waitForCommit {
                model.notice != nil && !model.dismissingPostIds.contains(postId) && !model.pagination.isLoading
            }
            XCTAssertThrowsError(try view.inspect().find(text: "Flagged post"))
            XCTAssertNoThrow(try view.inspect().find(text: "Next flagged post"))
            XCTAssertNoThrow(try view.inspect().find(text: "Automod flag dismissed"))
        }
    }

    private func makeModel() throws -> CommunityAutomodWorkspaceViewModel {
        try CommunityAutomodWorkspaceViewModel(
            client: makeClient(), slug: "test-community", canModerate: true
        )
    }

    private func waitForCommit(_ condition: @escaping @MainActor () -> Bool) async {
        let committed = expectation(description: "automod mutation reaches its committed state")
        var active = true
        defer { active = false }
        func observe() {
            guard active else { return }
            if condition() {
                active = false
                committed.fulfill()
                return
            }
            withObservationTracking {
                _ = condition()
            } onChange: {
                Task { @MainActor in observe() }
            }
        }
        observe()
        await fulfillment(of: [committed], timeout: 2)
    }
}
