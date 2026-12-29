import Foundation
import ViewInspector
@testable import VouchaFeatures
import VouchaModels
import VouchaTestSupport
import XCTest

@MainActor
final class ModerationReportsModeratorFilterTests: NativeRouteSurfaceViewModelTestCase {
    func testDismissRefreshesOnlyModeratorReports() async throws {
        let path = "/api/v1/reports"
        CannedFeedURLProtocol.queuedHandlers[path] = try [
            (ModerationReportsTestFixtures.cluster(reportIds: ["ordinary", "remaining"]), 200, 0),
            (ModerationReportsTestFixtures.cluster(reportIds: ["remaining"]), 200, 0)
        ]
        CannedFeedURLProtocol.handlers["/api/v1/reports/ordinary"] = (ModerationReportsTestFixtures.resolution, 200)
        let model = try ModerationReportsViewModel(client: makeClient(), viewerTier: .siteModerator)
        await model.toggleModeratorFilter()
        await model.perform(.dismiss, reportId: "ordinary")
        let urls = CannedFeedURLProtocol.capturedURLs
        XCTAssertEqual(urls.map(\.path), [path, path + "/ordinary", path])
        let refresh = try XCTUnwrap(urls.last?.query)
        XCTAssertTrue(refresh.contains("cluster=entity"))
        XCTAssertTrue(refresh.contains("about_community_moderator=true"))
        let cluster = try XCTUnwrap(model.clusters.first)
        XCTAssertEqual(model.activeReports(in: cluster).map(\.id), ["remaining"])
    }

    func testFilterResetsCursorAndDoesNotFallBackToUnfilteredReportsOnFailure() async throws {
        let path = "/api/v1/reports"
        let first = ModerationReportsTestFixtures.clustered
        var json = try XCTUnwrap(JSONSerialization.jsonObject(with: first) as? [String: Any])
        var results = try XCTUnwrap(json["results"] as? [[String: Any]])
        results[0]["about_community_moderator"] = true
        json["results"] = results
        let marked = try JSONSerialization.data(withJSONObject: json)
        CannedFeedURLProtocol.queuedHandlers[path] = [
            (first, 200, 0), (marked, 200, 0),
            (ApiFixtureLoader.data("native.moderation.reports.clustered.page-2"), 200, 0),
            (Data(), 403, 0)
        ]
        let model = try ModerationReportsViewModel(client: makeClient(), viewerTier: .administrator)
        await model.load()
        let filters = ModerationReportsFilters(viewModel: model)
        XCTAssertNoThrow(try filters.inspect().find(button: "Only reports about community moderators"))
        await model.toggleModeratorFilter()
        let query = try XCTUnwrap(CannedFeedURLProtocol.capturedURLs.last?.query)
        XCTAssertTrue(query.contains("about_community_moderator=true"))
        XCTAssertFalse(query.contains("after="))
        XCTAssertNoThrow(try filters.inspect().find(button: "Show all reports"))
        let card = try StaffModerationReportClusterCard(
            cluster: XCTUnwrap(model.clusters.first), viewModel: model, onNavigate: { _ in }, onConfirm: { _ in }
        )
        XCTAssertNoThrow(try card.inspect().find(text: "About community moderator"))
        await model.loadMore()
        let next = try XCTUnwrap(CannedFeedURLProtocol.capturedURLs.last?.query)
        XCTAssertTrue(next.contains("after="))
        XCTAssertTrue(next.contains("about_community_moderator=true"))
        await model.load()
        XCTAssertNotNil(model.loadError)
        XCTAssertEqual(model.mode, .grouped)
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.count, 4)
    }
}
