import Foundation
import ViewInspector
@testable import VouchaFeatures
import XCTest

@MainActor
final class TopicHierarchyTests: NativeRouteSurfaceViewModelTestCase {
    func testEachHeadingShowsItsOwnMinimumCount() async throws {
        let data = ApiFixtureLoader.data("native.topics.hierarchy")
        var body = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
        body["topic_children_total_count"] = 7
        var rows = try XCTUnwrap(body["topic_children"] as? [[String: Any]])
        rows[0]["default_subpage"] = "posts"
        body["topic_children"] = rows
        CannedFeedURLProtocol.handlers["/api/v1/topics/test-topic"] = try (
            JSONSerialization.data(withJSONObject: body), 200
        )
        let match = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/topic/test-topic")?.match)
        let entry = try entry(for: .topicDetail)
        let model = try NativeRouteSurfaceViewModel(entry: entry, client: makeClient(), routeMatch: match)
        await model.load()
        var paths: [String] = []
        let screen = NativeDetailSurface(entry: entry, viewModel: model, onNavigate: { paths.append($0) })
        let sections = try screen.inspect().findAll(TopicHierarchySection.self)
        let parents = try XCTUnwrap(sections.first { (try? $0.find(text: "Parent topics")) != nil })
        let children = try XCTUnwrap(sections.first { (try? $0.find(text: "Subtopics")) != nil })
        XCTAssertNoThrow(try parents.find(text: "2+"))
        XCTAssertNoThrow(try children.find(text: "7+"))
        try children.find(button: "Travel").tap()
        XCTAssertEqual(paths, ["/topic/travel/posts"])
    }

    func testIndependentTopicPagesSurviveFailureAndNavigate() async throws {
        let client = try makeClient()
        let match = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/topic/test-topic")?.match)
        let model = try NativeRouteSurfaceViewModel(
            entry: entry(for: .topicDetail), client: client, routeMatch: match
        )
        let path = "/api/v1/topics/topic-1"
        CannedFeedURLProtocol.handlers["/api/v1/topics/test-topic"] = (
            ApiFixtureLoader.data("native.topics.hierarchy"),
            200
        )
        await model.load()
        let parents = try XCTUnwrap(model.topicParents)
        let children = try XCTUnwrap(model.topicChildren)
        XCTAssertEqual(parents.total, 2)
        XCTAssertEqual(children.total, 2)
        CannedFeedURLProtocol.handlers[path] = (Data(), 503)
        await parents.next(client: client)
        XCTAssertTrue(parents.failed)
        XCTAssertEqual(parents.cursor, "parent+/=")
        CannedFeedURLProtocol.handlers[path] = (ApiFixtureLoader.data("native.topics.hierarchy.children"), 200)
        await children.next(client: client)
        XCTAssertEqual(children.topics.map(\.name), ["Travel", "Miles"])
        XCTAssertNil(children.cursor)
        XCTAssertTrue(parents.failed)
        CannedFeedURLProtocol.handlers[path] = (ApiFixtureLoader.data("native.topics.hierarchy.parents"), 200)
        await parents.next(client: client)
        XCTAssertNil(parents.cursor)
        XCTAssertEqual(parents.topics.map(\.name), ["Finance", "Money"])
        XCTAssertEqual(children.topics.map(\.name), ["Travel", "Miles"])
        let urls = CannedFeedURLProtocol.capturedURLs.filter { $0.path == path }
        let queries = urls.compactMap { URLComponents(url: $0, resolvingAgainstBaseURL: false)?.queryItems }
        XCTAssertEqual(queries, [
            [URLQueryItem(name: "parents_after", value: "parent+/=")],
            [URLQueryItem(name: "children_after", value: "child+/=")],
            [URLQueryItem(name: "parents_after", value: "parent+/=")]
        ])
        var paths: [String] = []
        let screen = try NativeDetailSurface(
            entry: entry(for: .topicDetail), viewModel: model, onNavigate: { paths.append($0) }
        )
        let sections = try screen.inspect().findAll(TopicHierarchySection.self)
        XCTAssertEqual(sections.count, 2)
        for section in sections {
            XCTAssertNoThrow(try section.find(text: "2+"))
        }
        try screen.inspect().find(button: "Money").tap()
        try screen.inspect().find(button: "Miles").tap()
        XCTAssertEqual(paths, ["/topic/money", "/topic/miles"])
    }
}
