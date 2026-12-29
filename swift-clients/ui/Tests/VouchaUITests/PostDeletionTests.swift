import Foundation
@testable import VouchaFeatures
import VouchaTestSupport
import XCTest

@MainActor
final class PostDeletionTests: NativeRouteSurfaceViewModelTestCase {
    func testCommunityRemovalRequiresNewDecisionWithObservedState() async throws {
        try await verifyRefreshAfterFirstDelete(conflict: false)
    }

    func testConflictRefreshesWithoutRetryingDelete() async throws {
        try await verifyRefreshAfterFirstDelete(conflict: true)
    }

    private func verifyRefreshAfterFirstDelete(conflict: Bool) async throws {
        let path = "/api/v1/posts/post-a"
        let reports = "/api/v1/reports"
        CannedFeedURLProtocol.handlers[reports] = try (ModerationReportsTestFixtures.staffFlat(ids: ["a"]), 200)
        let model = try ModerationReportsViewModel(client: makeClient(), viewerTier: .administrator)
        await model.updateMode(.flat)
        model.toggleSelection("a")
        CannedFeedURLProtocol.handlers[reports] = try (
            ModerationReportsTestFixtures.staffFlat(ids: ["a"], removedIds: ["a"]), 200
        )
        CannedFeedURLProtocol.handlers[path] = conflict
            ? (Data("{}".utf8), 409)
            : (ApiFixtureLoader.data("native.moderation.delete-post.removed-from-community"), 200)

        await model.perform(.removeTarget, reportId: "a")

        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 1)
        XCTAssertNil(CannedFeedURLProtocol.capturedURLs.first { $0.path == path }?.query)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(reports), 2)
        XCTAssertEqual(model.report(id: "a")?.removedFromCommunity, true)
        XCTAssertTrue(model.selectedReportIds.isEmpty)
        XCTAssertEqual(model.notice == nil, conflict)
        CannedFeedURLProtocol.handlers[path] = (ModerationReportsTestFixtures.deleted, 200)
        await model.perform(.removeTarget, reportId: "a")
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.last?.query, "expected_removed=true")
        XCTAssertNil(model.report(id: "a"))
    }
}
