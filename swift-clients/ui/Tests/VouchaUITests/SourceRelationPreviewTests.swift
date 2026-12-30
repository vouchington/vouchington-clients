import Foundation
import ViewInspector
@testable import VouchaFeatures
import XCTest

@MainActor
final class SourceRelationPreviewTests: NativeRouteSurfaceViewModelTestCase {
    private let path = "/api/v1/topics/topic-1/relation-previews"

    private func source() throws -> NativeRouteSurfaceViewModel {
        CannedFeedURLProtocol.handlers["/api/v1/rss-feeds"] = (ApiFixtureLoader.data("swift.rss-feeds.default"), 200)
        CannedFeedURLProtocol.handlers["/api/v1/bookmarks/rss_feed/feed-1"] = (
            Data(#"{"bookmarks":{"follow":true}}"#.utf8), 200
        )
        CannedFeedURLProtocol.handlers["/api/v1/rss-feeds/feed-1"] = (
            Data(#"{"can_view_latest_crawl":true}"#.utf8), 200
        )
        let route = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/source/test-topic"))
        return try NativeRouteSurfaceViewModel(
            entry: route.entry, client: makeClient(), routeMatch: route.match
        )
    }

    private func previews() throws -> Data {
        func section(_ id: String, _ data: [String: String]) -> [String: Any] {
            [
                "page_info": ["has_next_page": false], "results": [["id": "relation"]],
                "entity_relations": ["relation": [
                    "id": "relation", "subject_id": "topic-1", "object_id": id, "object_data": data,
                    "created_by_id": NSNull(), "created_at": "2026-06-01T12:00:00Z"
                ]]
            ]
        }
        return try JSONSerialization.data(withJSONObject: [
            "category": section("a", ["name": "Finance", "slug": "finance"]),
            "related": section("b", ["name": "Budgeting", "slug": "budgeting"]),
            "publisher_type": section("c", ["name": "Blog", "slug": "blog", "topic_type": "topic"]),
            "faq": section("d", ["title": "How it works", "slug": "help", "post_type": "discussion"])
        ])
    }

    func testSourceAppearsBeforeTopicPreviewsAndKeepsFeedBookmarks() async throws {
        let model = try source()
        CannedFeedURLProtocol.handlers[path] = try (previews(), 200)
        CannedFeedURLProtocol.suspendResponse(path: path)
        async let loading: Void = model.load()
        let suspended = await CannedFeedURLProtocol.waitForSuspendedResponse(path: path)
        XCTAssertTrue(suspended)
        if case .loaded = model.state {} else { XCTFail("The source should already be visible") }
        XCTAssertEqual(model.rows.first?.title, "Example Feed")
        XCTAssertEqual(model.rows.last?.targetPath, "/source/test-topic/crawls")
        CannedFeedURLProtocol.releaseResponse(path: path)
        await loading
        XCTAssertEqual(model.detailRelationEntityType, "rss_feed")
        XCTAssertEqual(model.detailRelationEntityId, "feed-1")
        XCTAssertEqual(model.detailRelationBookmarks["follow"], true)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 1)
        var routes: [String] = []
        let surface = try NativeDetailSurface(
            entry: entry(for: .sourceDetail), viewModel: model, onNavigate: { routes.append($0) }
        )
        let buttons = try surface.inspect().findAll(ViewType.Button.self)
        for title in ["Finance", "Budgeting", "How it works", "Blog"] {
            try XCTUnwrap(buttons.first { (try? $0.labelView().find(text: title)) != nil }).tap()
        }
        XCTAssertEqual(routes, ["/topic/finance", "/topic/budgeting", "/discussion/help", "/topic/blog"])
    }

    func testFailedPreviewDoesNotReplaceTheSourceOrRetryWithItsFeedId() async throws {
        let model = try source()
        CannedFeedURLProtocol.handlers[path] = (Data(), 503)
        await model.load()
        XCTAssertEqual(model.rows.first?.title, "Example Feed")
        XCTAssertEqual(model.rows.last?.targetPath, "/source/test-topic/crawls")
        let requests = CannedFeedURLProtocol.capturedURLs.filter { $0.path.hasSuffix("/relation-previews") }
        XCTAssertEqual(requests.map(\.path), [path])
        guard case .loaded = model.state else { return XCTFail("Preview failure replaced the source") }
    }

    func testLatePreviewsCannotLeakIntoReloadedSourceWithoutATopic() async throws {
        let model = try source()
        CannedFeedURLProtocol.handlers[path] = try (previews(), 200)
        CannedFeedURLProtocol.suspendResponse(path: path)
        async let loading: Void = model.load()
        let suspended = await CannedFeedURLProtocol.waitForSuspendedResponse(path: path)
        XCTAssertTrue(suspended)
        model.state = .idle
        CannedFeedURLProtocol.handlers["/api/v1/rss-feeds"] = (Data("""
        {"results":[{"id":"feed-1","title":"Updated","feed_type":"article",
                     "rss_feed_url":{"url":"https://example.com/feed"}}]}
        """.utf8), 200)
        await model.load()
        CannedFeedURLProtocol.releaseResponse(path: path)
        await loading
        XCTAssertEqual(model.rows.first?.title, "Updated")
        XCTAssertFalse(model.rows.contains { $0.title == "Finance" })
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 1)
    }
}
