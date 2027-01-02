import Foundation
@testable import VouchaFeatures
import XCTest

@MainActor
final class NativeTopicExperiencesViewModelTests: NativeRouteSurfaceViewModelTestCase {
    private let posts = TopicExperiencesStub.posts

    func testShowLoadsTheSummaryAndTheFirstPageWithTheWebsQuery() async throws {
        TopicExperiencesStub.producer()
        let topic = TopicExperiencesStub.producerTopic
        var resolved: [String] = []
        let model = try NativeTopicExperiencesViewModel(client: makeClient()) { resolved.append($0) }

        await model.show(topic: topic)
        await model.show(topic: topic)

        XCTAssertEqual(resolved, ["id-\(topic)", "id-\(topic)"])
        XCTAssertEqual(model.summary.map(\.count), [1, 1, 1])
        XCTAssertEqual(model.pagination.items.map { $0.id.suffix(4) }.sorted(), ["1111", "1112", "1113", "1114"])
        XCTAssertFalse(model.pagination.hasMore)
        let urls = CannedFeedURLProtocol.capturedURLs.filter { $0.path == posts }
        XCTAssertEqual(urls.count, 1)
        for (name, value) in [
            ("experience_topic", "id-\(topic)"), ("post_types", "experience"), ("sort", "new"),
            ("time_range", "all"), ("limit", "25")
        ] {
            XCTAssertEqual(query(name, in: urls.first), value, name)
        }
    }

    func testSearchAndSortRestartPagingAndKeepFiltersOnContinuation() async throws {
        TopicExperiencesStub.topic("alpha")
        TopicExperiencesStub.summary("alpha", approved: 1)
        CannedFeedURLProtocol.queuedHandlers[posts] = [
            (TopicExperiencesStub.page(["old"], next: "old"), 200, 0),
            (TopicExperiencesStub.page(["one"], next: "next"), 200, 0),
            (TopicExperiencesStub.page(["two"]), 200, 0),
            (TopicExperiencesStub.page(["new"]), 200, 0)
        ]
        let model = try NativeTopicExperiencesViewModel(client: makeClient())
        await model.show(topic: "alpha")
        model.searchText = " A&B "
        await model.applyFilters(hot: true)
        model.searchText = ""
        await model.loadMore()
        XCTAssertEqual(model.pagination.items.map(\.id), ["one", "two"])
        await model.applyFilters(hot: true)
        XCTAssertEqual(model.pagination.items.map(\.id), ["new"])
        let urls = CannedFeedURLProtocol.capturedURLs.filter { $0.path == posts }
        XCTAssertEqual(urls.map { query("q", in: $0) }, [nil, "A&B", "A&B", nil])
        XCTAssertEqual(urls.map { query("sort", in: $0) }, ["new", "hot", "hot", "hot"])
        XCTAssertEqual(urls.map { query("after", in: $0) }, [nil, nil, "next", nil])
    }

    func testSummaryAndListFailApartAndEachCanBeRetried() async throws {
        TopicExperiencesStub.topic("alpha")
        TopicExperiencesStub.summary("alpha", approved: 1, status: 500)
        CannedFeedURLProtocol.queuedHandlers[posts] = [
            (Data("{}".utf8), 500, 0), (TopicExperiencesStub.page(["one"]), 200, 0)
        ]
        let model = try NativeTopicExperiencesViewModel(client: makeClient())

        await model.show(topic: "alpha")
        guard case .error = model.summaryState else { return XCTFail("Expected a summary failure") }
        XCTAssertNotNil(model.pagination.lastError)

        TopicExperiencesStub.summary("alpha", approved: 1)
        await model.reloadSummary()
        XCTAssertEqual(model.summary.map(\.count), [1])
        XCTAssertNotNil(model.pagination.lastError)
        await model.loadMore()
        XCTAssertEqual(model.pagination.items.map(\.id), ["one"])
        XCTAssertNil(model.pagination.lastError)
    }

    func testAFailedPageKeepsRowsAndARepeatedCursorStopsPaging() async throws {
        TopicExperiencesStub.topic("alpha")
        TopicExperiencesStub.summary("alpha", approved: 0)
        CannedFeedURLProtocol.queuedHandlers[posts] = [
            (TopicExperiencesStub.page(["one"], next: "c1=="), 200, 0),
            (Data("{}".utf8), 500, 0),
            (TopicExperiencesStub.page(["one", "two"], next: "c1=="), 200, 0)
        ]
        let model = try NativeTopicExperiencesViewModel(client: makeClient())

        await model.show(topic: "alpha")
        await model.loadMore()
        XCTAssertEqual(model.pagination.items.map(\.id), ["one"])
        XCTAssertNotNil(model.pagination.lastError)
        await model.loadMore()

        XCTAssertEqual(model.pagination.items.map(\.id), ["one", "two"])
        XCTAssertFalse(model.pagination.hasMore)
        let urls = CannedFeedURLProtocol.capturedURLs.filter { $0.path == posts }
        XCTAssertEqual(urls.map { query("after", in: $0) }, [nil, "c1==", "c1=="])
    }

    func testAPageWithoutRowsIsFollowedToTheNextOne() async throws {
        TopicExperiencesStub.topic("alpha")
        TopicExperiencesStub.summary("alpha", approved: 0)
        CannedFeedURLProtocol.queuedHandlers[posts] = [
            (TopicExperiencesStub.page([], next: "c1"), 200, 0), (TopicExperiencesStub.page(["one"]), 200, 0)
        ]
        let model = try NativeTopicExperiencesViewModel(client: makeClient())

        await model.show(topic: "alpha")

        XCTAssertEqual(model.pagination.items.map(\.id), ["one"])
    }

    func testAnotherTopicDropsTheLastOnesRowsAndItsLateAnswer() async throws {
        for slug in ["alpha", "beta"] {
            TopicExperiencesStub.topic(slug)
            TopicExperiencesStub.summary(slug, approved: slug == "alpha" ? 1 : 2)
        }
        CannedFeedURLProtocol.queuedHandlers[posts] = [
            (TopicExperiencesStub.page(["stale"]), 200, 0), (TopicExperiencesStub.page(["fresh"]), 200, 0)
        ]
        CannedFeedURLProtocol.suspendResponse(path: posts)
        let model = try NativeTopicExperiencesViewModel(client: makeClient())

        let first = Task { await model.show(topic: "alpha") }
        let firstSuspended = await CannedFeedURLProtocol.waitForSuspendedResponse(path: posts)
        XCTAssertTrue(firstSuspended)
        let second = Task { await model.show(topic: "beta") }
        let secondSuspended = await CannedFeedURLProtocol.waitForSuspendedResponse(path: posts, minimumCount: 2)
        XCTAssertTrue(secondSuspended)
        CannedFeedURLProtocol.releaseNewestResponse(path: posts)
        await second.value
        CannedFeedURLProtocol.releaseOldestResponse(path: posts)
        await first.value

        XCTAssertEqual(model.pagination.items.map(\.id), ["fresh"])
        XCTAssertEqual(model.summary.map(\.count), [2])
    }

    func testChoosingATimeRangeReloadsFromTheFirstPage() async throws {
        TopicExperiencesStub.topic("alpha")
        TopicExperiencesStub.summary("alpha", approved: 0)
        CannedFeedURLProtocol.queuedHandlers[posts] = [
            (TopicExperiencesStub.page(["old"], next: "c1"), 200, 0), (TopicExperiencesStub.page(["new"]), 200, 0)
        ]
        let model = try NativeTopicExperiencesViewModel(client: makeClient())

        await model.show(topic: "alpha")
        await model.select(timeRange: .lastWeek)

        XCTAssertEqual(model.pagination.items.map(\.id), ["new"])
        let last = CannedFeedURLProtocol.capturedURLs.last { $0.path == posts }
        XCTAssertEqual(query("time_range", in: last), "1w")
        XCTAssertNil(query("after", in: last))
    }

    private func query(_ name: String, in url: URL?) -> String? {
        url.flatMap { URLComponents(url: $0, resolvingAgainstBaseURL: false) }?
            .queryItems?.first { $0.name == name }?.value
    }
}
