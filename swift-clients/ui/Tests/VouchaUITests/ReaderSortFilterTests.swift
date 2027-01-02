import Foundation
@testable import VouchaFeatures
import XCTest

@MainActor
final class ReaderSortFilterTests: NativeRouteSurfaceViewModelTestCase {
    func testDirectoryReportsOnlyExplicitSortChanges() async throws {
        let client = try makeClient()
        CannedFeedURLProtocol.handlers["/api/v1/communities"] = (
            Data(#"{"results":[],"page_info":{"has_next_page":false,"end_cursor":null},"communities":{}}"#.utf8), 200
        )
        CannedFeedURLProtocol.handlers["/api/v1/events"] = (Data(), 204)
        let model = CommunityBrowseViewModel(client: client, isSignedIn: true)
        await model.search(query: "private")
        await model.changeSort(to: .discovery)
        XCTAssertNil(model.filterQueue.productSignalTask)
        await model.changeSort(to: .members)
        await model.changeSort(to: .members)
        await model.changeSort(to: .name)
        await model.changeSort(to: .discovery)
        await model.filterQueue.productSignalTask?.value

        let signedOut = CommunityBrowseViewModel(client: client, isSignedIn: false)
        await signedOut.changeSort(to: .members)
        XCTAssertNil(signedOut.filterQueue.productSignalTask)
        XCTAssertEqual(try filters(), ["members", "name", "discovery"].map {
            ["type": "filter", "search_kind": "communities", "filter_name": "sort", "filter_value": $0]
        })
    }

    func testExperiencesOmitSearchSubmissionAndUnchangedControls() async throws {
        TopicExperiencesStub.producer()
        CannedFeedURLProtocol.handlers["/api/v1/events"] = (Data(), 204)
        let client = try makeClient()
        let queue = ProductEventQueue(client: client)
        let model = NativeTopicExperiencesViewModel(client: client)
        await model.show(topic: TopicExperiencesStub.producerTopic)
        model.searchText = "private"
        await model.applyFilters(hot: false, queue: queue)
        await model.select(timeRange: .allTime, queue: queue)
        XCTAssertNil(queue.productSignalTask)
        await model.applyFilters(hot: true, queue: queue)
        await model.applyFilters(hot: true, queue: queue)
        await model.select(timeRange: .lastWeek, queue: queue)
        await model.select(timeRange: .lastWeek, queue: queue)
        await model.applyFilters(hot: false, queue: queue)
        await queue.productSignalTask?.value

        XCTAssertEqual(try filters(), [
            ["type": "filter", "search_kind": "posts", "filter_name": "sort", "filter_value": "hot"],
            ["type": "filter", "search_kind": "posts", "filter_name": "time_range", "filter_value": "1w"],
            ["type": "filter", "search_kind": "posts", "filter_name": "sort", "filter_value": "new"]
        ])
    }

    private func filters() throws -> [[String: String]] {
        try CannedFeedURLProtocol.capturedRequests.filter { $0.url.path == "/api/v1/events" }.flatMap { request in
            XCTAssertEqual(request.method, "POST")
            let body = try XCTUnwrap(request.body)
            let batch = try JSONDecoder().decode([String: [[String: String]]].self, from: Data(body.utf8))
            return try XCTUnwrap(batch["events"])
        }
    }
}
