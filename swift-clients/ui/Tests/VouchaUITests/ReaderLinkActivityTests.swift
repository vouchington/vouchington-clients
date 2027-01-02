import SwiftUI
import ViewInspector
import VouchaAPI
import VouchaDesignSystem
@testable import VouchaFeatures
import VouchaModels
import XCTest

@MainActor
final class ReaderLinkActivityTests: NativeRouteSurfaceViewModelTestCase {
    private let item = "00000000-0000-7000-8000-000000000001"
    private let post = "00000000-0000-7000-8000-000000000002"

    func testExplicitDoneReportsOneCloseAfterOpenAndNoCloseForDisappearance() async throws {
        let id = "00000000-0000-7000-8000-000000007886"
        CannedFeedURLProtocol.handlers["/api/v1/rss-feed-items/\(id)"] = (
            ApiFixtureLoader.data("native.rss-feed-item.detail.default"), 200
        )
        let route = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/news"))
        let model = try NativeRouteSurfaceViewModel(
            entry: route.entry, client: makeClient(), routeMatch: route.match,
            routeQuery: "rss_item=\(id)", isSignedIn: true
        )
        model.closeFocusedItemWithButton(id)
        await model.load()
        model.endProductSurfaceActivation()
        model.beginProductSurfaceActivation()
        await model.load()
        await settleProductSignals(model)
        XCTAssertNil(ProductEvent(closingRssItemWithButton: "invalid"))
        var returned = false
        let surface = NativeFocusedRssFeedItemSurface(viewModel: model, playbackController: nil) {
            returned = true
        }
        try surface.inspect().find(button: "Done").tap()
        XCTAssertTrue(returned)
        model.closeFocusedItemWithButton(id)
        await settleProductSignals(model)
        let batches = try CannedFeedURLProtocol.capturedRequests.filter { $0.url.path == "/api/v1/events" }.map {
            try JSONDecoder().decode([String: [[String: String]]].self, from: Data(XCTUnwrap($0.body).utf8))
        }
        XCTAssertEqual(batches.count, 2)
        XCTAssertEqual(batches.first?["events"]?.compactMap { $0["type"] }, ["page_view", "open"])
        XCTAssertEqual(batches.last?["events"], [[
            "type": "close", "target_kind": "rss_feed_item", "target_id": id, "method": "button"
        ]])
    }

    func testFilterEventBoundsTheCopyByUnicodeScalar() async throws {
        let model = try NativeRouteSurfaceViewModel(
            entry: entry(for: .feedNews),
            client: makeClient(),
            isSignedIn: true
        )
        let prefix = String(repeating: "x", count: 499) + "🚆"
        let value = prefix + "tail"
        XCTAssertNil(ProductEvent(feed: .posts, filter: .feedType, value: ""))
        model.productQueue.enqueue(ProductEvent(feed: .posts, filter: .feedType, value: value))
        await settleProductSignals(model)
        let body = try XCTUnwrap(CannedFeedURLProtocol.capturedRequests.first?.body)
        let events = try JSONDecoder().decode([String: [[String: String]]].self, from: Data(body.utf8))
        XCTAssertEqual(events["events"]?.first?["filter_value"], prefix)
        XCTAssertEqual(value.unicodeScalars.count, 504)
    }

    func testFeedFilterOnlySendsExplicitChangesAndNeverTheDraft() async throws {
        let model = try NativeRouteSurfaceViewModel(
            entry: entry(for: .feedNews),
            client: makeClient(),
            isSignedIn: true
        )
        var selected = false
        let toggle = Binding(get: { selected }, set: { selected = $0 }).recordingFilter(
            .hackerNews, feed: ContentType.news.eventFeed, queue: model.productQueue
        ) { $0 ? "1" : "0" }
        selected = true
        toggle.wrappedValue = true
        XCTAssertNil(model.productQueue.productSignalTask)
        toggle.wrappedValue = false
        toggle.wrappedValue = false
        XCTAssertFalse(selected)
        await settleProductSignals(model)
        let body = try XCTUnwrap(CannedFeedURLProtocol.capturedRequests.first?.body)
        let events = try JSONDecoder().decode([String: [[String: String]]].self, from: Data(body.utf8))
        XCTAssertEqual(events["events"], [
            ["type": "filter", "search_kind": "news", "filter_name": "hacker_news", "filter_value": "0"]
        ])
        XCTAssertEqual(ContentType.video.eventFeed, .videos)
        XCTAssertEqual(ContentType.podcast.eventFeed, .episodes)
    }

    func testDirectPlaybackUsesTheContainingPostOrItemWithoutTheMediaURL() async throws {
        let model = try NativeRouteSurfaceViewModel(
            entry: entry(for: .feedNews),
            client: makeClient(),
            isSignedIn: true
        )
        let embed = try JSONDecoder().decode(UrlEmbed.self, from: Data(#"{"mediaType":"video"}"#.utf8))
        model.productQueue.enqueue(ReaderLinkActivity.article(item).firstPlay)
        model.productQueue.enqueue(ReaderLinkActivity.post(post, embed).firstPlay)
        XCTAssertNil(ReaderLinkActivity.references(.rssFeedItem, item).firstPlay)
        await settleProductSignals(model)
        let body = try XCTUnwrap(CannedFeedURLProtocol.capturedRequests.first?.body)
        let events = try JSONDecoder().decode([String: [[String: String]]].self, from: Data(body.utf8))
        XCTAssertEqual(events["events"], [
            ["type": "play", "target_kind": "rss_feed_item", "target_id": item],
            ["type": "play", "target_kind": "post", "target_id": post]
        ])
    }

    func testArticleAndRenderedReferencesNavigateAndShareOneRequestWithView() async throws {
        let client = try makeClient()
        let model = try NativeRouteSurfaceViewModel(entry: entry(for: .feedNews), client: client, isSignedIn: true)
        let queue = model.productQueue
        let source = try XCTUnwrap(URL(string: "https://publisher.example/story?private=value"))
        let decoder = JSONDecoder()
        decoder.dateDecodingStrategy = .iso8601
        let references = try decoder.decode(HackerNewsReferences.self, from: Data("""
        {"storyCount":1,"commentCount":1,
         "stories":[{"hackerNewsItemId":101,"points":4,"replyCount":2,"postedAt":"2026-01-01T00:00:00Z"}],
         "comments":[{"hackerNewsItemId":303,"parentStoryItemId":101,"postedAt":"2026-01-02T00:00:00Z"}]}
        """.utf8))
        let links = try HackerNewsReferencesView(references: references, expanded: true)
            .inspect().findAll(ViewType.Link.self).map { try $0.url() }
        XCTAssertEqual(links.count, 2)
        let embed = try decoder.decode(UrlEmbed.self, from: Data("""
        {"mediaType":"article","rssFeedItemId":"\(item)"}
        """.utf8))
        var opened: [URL] = []
        let forward = OpenURLAction { opened.append($0)
            return .handled
        }
        queue.enqueue(ProductEvent(page: .rssFeedItem, id: item))
        ReaderLinkActivity.article(item).opener(queue: queue, forwarding: forward)(source)
        ReaderLinkActivity.article("malformed").opener(queue: queue, forwarding: forward)(source)
        ReaderLinkActivity.references(.rssFeedItem, item).opener(queue: queue, forwarding: forward)(links[0])
        ReaderLinkActivity.references(.post, post).opener(queue: queue, forwarding: forward)(links[1])
        ReaderLinkActivity.post(post, embed).opener(queue: queue, forwarding: forward)(source)
        XCTAssertEqual(opened, [source, source, links[0], links[1], source])
        XCTAssertTrue(CannedFeedURLProtocol.capturedRequests.isEmpty)
        await settleProductSignals(model)
        let requests = CannedFeedURLProtocol.capturedRequests
        XCTAssertEqual(requests.map(\.url.path), ["/api/v1/events"])
        let body = try XCTUnwrap(requests.first?.body)
        let events = try JSONDecoder().decode([String: [[String: String]]].self, from: Data(body.utf8))
        XCTAssertEqual(events["events"], [
            ["type": "page_view", "page_kind": "rss_feed_item", "page_id": item],
            ["type": "click", "page_kind": "rss_feed_item", "page_id": item, "target_kind": "article_url"],
            [
                "type": "click", "page_kind": "rss_feed_item", "page_id": item,
                "target_kind": "hacker_news", "target_id": "101"
            ],
            ["type": "click", "page_kind": "post", "page_id": post, "target_kind": "hacker_news", "target_id": "303"],
            ["type": "click", "page_kind": "post", "page_id": post, "target_kind": "rss_feed_item", "target_id": item]
        ])
    }

    func testInternalAndUnattributableLinksStayOutOfBatches() throws {
        let origin = try makeClient().baseURL
        let link = ReaderLinkActivity.article(item)
        for value in ["https://voucha.ai/news", "http://localhost:2999/home", "mailto:test@example.com"] {
            XCTAssertNil(try link.event(for: XCTUnwrap(URL(string: value)), origin: origin))
        }
        let reference = ReaderLinkActivity.references(.post, post)
        for value in ["0", "-1", "01", "123x", "1000000000000000"] {
            let url = try XCTUnwrap(URL(string: "https://news.ycombinator.com/item?id=\(value)"))
            XCTAssertNil(reference.event(for: url, origin: origin))
        }
        let source = try XCTUnwrap(URL(string: "https://example.org"))
        XCTAssertNil(reference.event(for: source, origin: origin))
        let video = try JSONDecoder().decode(UrlEmbed.self, from: Data(#"{"mediaType":"video"}"#.utf8))
        XCTAssertNil(ReaderLinkActivity.post(post, video).event(for: source, origin: origin))
        XCTAssertNil(ProductEvent(click: .source(postId: post, itemId: "invalid")))
    }

    func testSignedOutAndStaleQueuesForwardWithoutSending() async throws {
        let client = try makeClient()
        let scope = ReaderEventQueues()
        XCTAssertNil(scope.resolve(client: nil))
        let queue = try XCTUnwrap(scope.resolve(client: client))
        XCTAssertTrue(scope.resolve(client: client) === queue)
        let source = try XCTUnwrap(URL(string: "https://example.org"))
        var count = 0
        let forward = OpenURLAction { _ in count += 1
            return .handled
        }
        let link = ReaderLinkActivity.article(item)
        link.opener(queue: nil, forwarding: forward)(source)
        link.opener(queue: queue, forwarding: forward)(source)
        client.fenceSessionRequests()
        XCTAssertFalse(scope.resolve(client: client) === queue)
        link.opener(queue: queue, forwarding: forward)(source)
        XCTAssertEqual(count, 3)
        await queue.productSignalTask?.value
        XCTAssertTrue(CannedFeedURLProtocol.capturedRequests.isEmpty)
    }
}
