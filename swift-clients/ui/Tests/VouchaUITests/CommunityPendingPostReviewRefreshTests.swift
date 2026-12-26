import Foundation
@testable import VouchaFeatures
import VouchaLocalization
import XCTest

@MainActor
final class CommunityPendingPostReviewRefreshTests: NativeRouteSurfaceViewModelTestCase {
    private let pendingPath = "/api/v1/communities/builders/posts/pending"
    private let statsPath = "/api/v1/communities/builders/moderator-stats"
    private let approved = UiMessage(.nativeSwiftCommunityStatusApprovedPost)

    func testAReviewRefreshesOnlyWhatItChanges() async throws {
        handlePendingPosts()
        CannedFeedURLProtocol.handlers[statsPath] = (
            ApiFixtureLoader.data("web.communities.moderator-stats.default"), 200
        )
        let viewModel = try screen()

        await viewModel.pendingPostReviewed(approved)

        XCTAssertEqual(viewModel.statusMessage, approved)
        XCTAssertEqual(viewModel.summary.rows.map(\.icon), ["person", "checklist", "exclamationmark.triangle"])
        XCTAssertEqual(viewModel.summary.rows.first?.id, "user-1")
        XCTAssertEqual(viewModel.summary.rows.dropFirst().first?.detail, "0 queued")
        XCTAssertEqual(viewModel.summary.rows.last?.id, "reports")
        XCTAssertEqual(viewModel.moderationResults, [])
        XCTAssertEqual(Set(CannedFeedURLProtocol.capturedURLs.map(\.path)), [pendingPath, statsPath])
    }

    func testAFailedRefreshKeepsTheRowsAndSaysSo() async throws {
        CannedFeedURLProtocol.handlers[pendingPath] = (Data("{}".utf8), 422)
        registerEmptyCommunityModeratorStatsResponse(slug: "builders")
        let viewModel = try screen()

        await viewModel.pendingPostReviewed(approved)

        XCTAssertEqual(viewModel.summary.rows.map(\.id), ["old-moderator", "posts", "reports"])
        XCTAssertEqual(viewModel.state, .error(UiMessage(.nativeSwiftCommunityStatusUnableToLoadCommunity)))
    }

    func testOpeningModerationKeepsLaterReportPagesLoadable() async throws {
        handlePendingPosts()
        registerEmptyCommunityModeratorStatsResponse(slug: "builders")
        CannedFeedURLProtocol.handlers["/api/v1/communities/builders/reports/pending"] = try (
            pendingReportsWithANextPage(), 200
        )
        let viewModel = try screen()

        _ = try await viewModel.loadRows(client: makeClient())

        XCTAssertFalse(viewModel.pendingReportPagination.items.isEmpty)
        XCTAssertTrue(viewModel.pendingReportPagination.hasLoadedPage)
        XCTAssertTrue(viewModel.pendingReportPagination.hasMore)
    }

    func testModeratorCanLoadReportsForWaitingPostsWithoutStaffOnlyFields() async throws {
        handlePendingPosts()
        registerEmptyCommunityModeratorStatsResponse(slug: "builders")
        CannedFeedURLProtocol.handlers["/api/v1/communities/builders/reports/pending"] = (
            ApiFixtureLoader.data("native.community.pending-reports.waiting"), 200
        )
        let viewModel = try screen()

        _ = try await viewModel.loadRows(client: makeClient())

        XCTAssertEqual(viewModel.pendingReportPagination.items.first?.targetLabel, "Waiting for approval")
    }

    private func pendingReportsWithANextPage() throws -> Data {
        var response = try XCTUnwrap(JSONSerialization.jsonObject(
            with: ApiFixtureLoader.data("native.community.pending-reports.paginated")
        ) as? [String: Any])
        var pageInfo = try XCTUnwrap(response["page_info"] as? [String: Any])
        pageInfo["has_next_page"] = true
        pageInfo["end_cursor"] = "next-report-page"
        response["page_info"] = pageInfo
        return try JSONSerialization.data(withJSONObject: response)
    }

    private func handlePendingPosts() {
        CannedFeedURLProtocol.handlers[pendingPath] = (
            Data(#"{"results":[],"posts":{},"page_info":{"has_next_page":false,"end_cursor":null}}"#.utf8), 200
        )
    }

    private func screen() throws -> CommunityDetailViewModel {
        let viewModel = try CommunityDetailViewModel(client: makeClient(), slug: "builders", initialTab: .moderation)
        viewModel.summary.rows = [
            row(id: "old-moderator", icon: "person"),
            row(id: "posts", icon: "checklist"),
            row(id: "reports", icon: "exclamationmark.triangle")
        ]
        viewModel.moderationResults = [row(id: "platform-moderation", icon: "checkmark.shield")]
        return viewModel
    }

    private func row(id: String, icon: String) -> NativeRouteDestinationRow {
        NativeRouteDestinationRow(id: id, icon: icon, title: .verbatim(id), detail: .verbatim("stale"))
    }
}
