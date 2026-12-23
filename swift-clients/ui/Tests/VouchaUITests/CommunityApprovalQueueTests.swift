import Foundation
import ViewInspector
@testable import VouchaFeatures
import VouchaModels
import XCTest

@MainActor
final class CommunityApprovalQueueTests: NativeRouteSurfaceViewModelTestCase {
    private let queuePath = "/api/v1/communities/test-community/moderation-queue"

    func testQueueRequestsPostsWaitingForApprovalAndNeverTheRemovedSource() async throws {
        CannedFeedURLProtocol.handlers[queuePath] = (heldQueue(), 200)
        let model = try makeModel()

        await model.loadNextPage()

        let url = try XCTUnwrap(CannedFeedURLProtocol.capturedURLs.last { $0.path == queuePath })
        let query = try XCTUnwrap(URLComponents(url: url, resolvingAgainstBaseURL: false)?.queryItems)
        XCTAssertEqual(query.first { $0.name == "source" }?.value, "community_review")
        XCTAssertEqual(model.pagination.items.map(\.targetLabel), ["Held post"])
    }

    func testHeldPostShowsTheHoldAndItsRuleAndOpensNatively() async throws {
        var navigatedPaths: [String] = []
        let view = try await queueView(heldQueue()) { navigatedPaths.append($0) }

        XCTAssertNoThrow(try view.inspect().find(text: "Held by automod"))
        XCTAssertNoThrow(try view.inspect().find(text: "Rule: No referral links"))
        try view.inspect().find(button: "Held post").tap()
        XCTAssertEqual(navigatedPaths, ["/discussion/held-post"])
    }

    func testHoldWithoutRuleTextShowsOnlyTheHold() async throws {
        let view = try await queueView(heldQueue { $0["automod_hold"] = ["rule_id": NSNull(), "rule_text": NSNull()] })

        XCTAssertNoThrow(try view.inspect().find(text: "Held by automod"))
        XCTAssertThrowsError(try view.inspect().find(ViewType.Text.self, where: { try $0.string().hasPrefix("Rule:") }))
    }

    func testOrdinaryWaitingPostShowsNoHold() async throws {
        let view = try await queueView(heldQueue { $0["automod_hold"] = NSNull() })

        XCTAssertNoThrow(try view.inspect().find(button: "Held post"))
        XCTAssertThrowsError(try view.inspect().find(text: "Held by automod"))
        XCTAssertThrowsError(try view.inspect().find(ViewType.Text.self, where: { try $0.string().hasPrefix("Rule:") }))
    }

    func testMemberResponseClearsRowsAndStopsPagination() async throws {
        CannedFeedURLProtocol.handlers[queuePath] = (heldQueue(), 200)
        let model = try makeModel()
        await model.loadNextPage()
        CannedFeedURLProtocol.handlers[queuePath] = (heldQueue(viewerTier: "member"), 200)
        await model.refresh()
        XCTAssertFalse(model.canModerate)
        XCTAssertTrue(model.pagination.items.isEmpty)
        let count = CannedFeedURLProtocol.capturedURLs.count
        await model.loadNextPage()
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.count, count)
    }

    func testUnknownSourceIsFilteredWithoutDroppingTheContinuationCursor() async throws {
        CannedFeedURLProtocol.handlers[queuePath] = (
            heldQueue(nextCursor: "next") { $0["queue_source"] = "future_review_source" }, 200
        )
        let model = try makeModel()
        await model.loadNextPage()
        XCTAssertTrue(model.pagination.items.isEmpty)
        CannedFeedURLProtocol.handlers[queuePath] = (heldQueue(), 200)
        await model.loadNextPage()
        XCTAssertEqual(model.pagination.items.map(\.targetLabel), ["Held post"])
        let url = try XCTUnwrap(CannedFeedURLProtocol.capturedURLs.last { $0.path == queuePath })
        let query = try XCTUnwrap(URLComponents(url: url, resolvingAgainstBaseURL: false)?.queryItems)
        XCTAssertEqual(query.first { $0.name == "after" }?.value, "next")
    }

    func testKnownMemberDoesNotRequestModeratorQueue() async throws {
        let model = try CommunityApprovalQueueViewModel(
            client: makeClient(), slug: "test-community", canModerate: false
        )
        await model.loadNextPage()
        XCTAssertTrue(CannedFeedURLProtocol.capturedURLs.isEmpty)
    }

    private func makeModel() throws -> CommunityApprovalQueueViewModel {
        CannedFeedURLProtocol.handlers["/api/v1/communities/test-community/posts/pending"] = (
            CommunityApprovalTestSupport.pendingPage([]), 200
        )
        return try CommunityApprovalQueueViewModel(client: makeClient(), slug: "test-community", canModerate: true)
    }

    private func queueView(
        _ data: Data,
        onNavigate: @escaping (String) -> Void = { _ in }
    ) async throws -> CommunityApprovalQueueView {
        CannedFeedURLProtocol.handlers[queuePath] = (data, 200)
        let model = try makeModel()
        await model.loadNextPage()
        return CommunityApprovalQueueView(viewModel: model, onNavigate: onNavigate)
    }

    private func heldQueue(
        viewerTier: String = "moderator",
        nextCursor: String? = nil,
        change: (inout [String: Any]) -> Void = { _ in }
    ) -> Data {
        let fixture = ApiFixtureLoader.data("native.communities.moderation-queue.held.default")
        guard var page = try? JSONSerialization.jsonObject(with: fixture) as? [String: Any],
              var entry = (page["entries"] as? [[String: Any]])?.first else { return Data() }
        change(&entry)
        page["entries"] = [entry]
        page["viewer_tier"] = viewerTier
        if let nextCursor {
            page["page_info"] = ["end_cursor": nextCursor, "has_next_page": true, "start_cursor": NSNull()]
        }
        return (try? JSONSerialization.data(withJSONObject: page)) ?? Data()
    }
}
