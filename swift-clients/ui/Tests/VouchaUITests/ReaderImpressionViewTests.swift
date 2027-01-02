import SwiftUI
#if os(macOS)
    import AppKit
#endif
import VouchaAPI
import VouchaCore
@testable import VouchaFeatures
import XCTest

@MainActor
final class ReaderImpressionViewTests: NativeRouteSurfaceViewModelTestCase {
    private let item = UUID().uuidString

    #if os(macOS)
        func testMountedListReportsTheVisibleItemAndNotAPreloadedOffscreenRow() async throws {
            let path = "/api/v1/events"
            let queue = try ProductEventQueue(client: makeClient())
            let offscreen = UUID().uuidString
            CannedFeedURLProtocol.handlers[path] = (Data(), 204)
            let recorded = expectation(description: "Loaded first impression")
            CannedFeedURLProtocol.suspendResponse(path: path) { recorded.fulfill() }
            defer {
                queue.invalidate()
                CannedFeedURLProtocol.releaseResponse(path: path)
            }
            let barrier = CannedFeedURLProtocol.requestBarrier(path: path, method: "POST")
            var reveal: (() -> Void)?
            let appeared = expectation(description: "List mounted")
            let list = ScrollViewReader { proxy in
                List {
                    Text(verbatim: "First").frame(height: 120).readerItem(self.item, position: 0)
                    Color.clear.frame(height: 800)
                    Text(verbatim: "Later").readerItem(offscreen, position: 1).id(offscreen)
                }
                .readerViewport()
                .onAppear {
                    reveal = { proxy.scrollTo(offscreen) }
                    appeared.fulfill()
                }
            }
            .frame(width: 320, height: 260)
            .trackingImpressions(.news)
            .environment(\.readerQueue, queue)
            let controller = NSHostingController(rootView: list)
            let window = NSWindow(
                contentRect: NSRect(x: 0, y: 0, width: 320, height: 260),
                styleMask: [.borderless], backing: .buffered, defer: false
            )
            window.isReleasedWhenClosed = false
            window.contentViewController = controller
            window.orderFront(nil)
            defer { window.close() }
            await fulfillment(of: [appeared], timeout: 5)
            controller.view.layoutSubtreeIfNeeded()
            await fulfillment(of: [recorded], timeout: 5)
            let request = try await barrier.wait()
            let body = try XCTUnwrap(request.body)
            XCTAssertTrue(body.contains(item))
            XCTAssertFalse(body.contains(offscreen))
            CannedFeedURLProtocol.releaseResponse(path: path)
            await queue.productSignalTask?.value
            let scrolled = expectation(description: "Newly visible row recorded")
            CannedFeedURLProtocol.suspendResponse(path: path) { scrolled.fulfill() }
            let next = CannedFeedURLProtocol.requestBarrier(path: path, method: "POST")
            try XCTUnwrap(reveal)()
            await fulfillment(of: [scrolled], timeout: 5)
            let second = try await next.wait()
            let nextBody = try XCTUnwrap(second.body)
            XCTAssertTrue(nextBody.contains(offscreen))
            XCTAssertFalse(nextBody.contains(item))
        }

    #endif

    func testFirstIntersectionCountsTallCardsButNotPreloadedRowsOrEmptyFrames() {
        let row = VisibleReaderItem(identity: ObjectIdentifier(self), id: item, position: 0)
        let size = CGSize(width: 300, height: 1_000)
        let viewport = CGRect(x: 0, y: 500, width: 300, height: 250)
        XCTAssertNil(row.visible(in: nil, size: size))
        XCTAssertNil(row.visible(in: viewport, size: .zero))
        XCTAssertNil(row.visible(in: viewport.offsetBy(dx: 0, dy: 500), size: size))
        XCTAssertNil(row.visible(in: viewport.offsetBy(dx: 0, dy: -750), size: size))
        XCTAssertEqual(row.visible(in: viewport, size: size), row)
        XCTAssertEqual(row.visible(in: viewport.offsetBy(dx: 0, dy: -749), size: size), row)
    }

    func testMountedQueryPreservesFirstPositionAndResetsOnFilterOrViewerChange() async throws {
        let tracker = ReaderImpressions()
        let queue = try ProductEventQueue(client: makeClient())
        let first = try XCTUnwrap(tracker.session(list: .posts, query: ["7d"], queue: queue))
        XCTAssertTrue(queue.pendingProductEvents.isEmpty)
        first.record(id: item, position: 5)
        let refresh = try XCTUnwrap(tracker.session(list: .posts, query: ["7d"], queue: queue))
        refresh.record(id: item, position: 0)
        let changed = try XCTUnwrap(tracker.session(list: .posts, query: ["filter:30d"], queue: queue))
        first.record(id: UUID().uuidString, position: 2)
        changed.record(id: item, position: 1)
        await queue.productSignalTask?.value
        let request = try XCTUnwrap(CannedFeedURLProtocol.capturedRequests.first)
        let body = try XCTUnwrap(request.body)
        let json = try XCTUnwrap(JSONSerialization.jsonObject(with: Data(body.utf8)) as? [String: [[String: Any]]])
        let events = try XCTUnwrap(json["events"])
        XCTAssertEqual(events.compactMap { $0["position"] as? Int }, [5, 1])
        XCTAssertEqual(events.compactMap { $0["item_id"] as? String }, [item, item])
        XCTAssertFalse(body.contains("filter:30d"))
        XCTAssertNil(tracker.session(list: .posts, query: [], queue: nil))
        changed.record(id: UUID().uuidString, position: 1)
        XCTAssertNil(queue.productSignalTask)
        let next = try ProductEventQueue(client: makeClient())
        let session = try XCTUnwrap(tracker.session(list: .posts, query: ["filter:30d"], queue: next))
        session.record(id: item, position: 2)
        XCTAssertEqual(next.pendingProductEvents.count, 1)
        next.invalidate()
    }

    func testSignedOutListDoesNotCollectRows() throws {
        let tracker = ReaderImpressions()
        XCTAssertNil(tracker.session(list: .news, query: [], queue: ProductEventQueue(client: nil)))
        let queue = try ProductEventQueue(client: makeClient())
        XCTAssertNil(tracker.session(list: nil, query: [], queue: queue))
    }

    func testGlobalPrivacyControlDisablesImpressionSessions() throws {
        let configuration = URLSessionConfiguration.ephemeral
        configuration.httpAdditionalHeaders = ["Sec-GPC": "1"]
        let client = try APIClient(
            config: AppConfig(baseURL: XCTUnwrap(URL(string: "http://localhost:2999")), turnstileSiteKey: "test"),
            protocolClasses: [CannedFeedURLProtocol.self], sessionConfiguration: configuration
        )
        let queue = ProductEventQueue(client: client)
        XCTAssertNil(ReaderImpressions().session(list: .news, query: [], queue: queue))
    }

    func testNativeRoutesUseTheirRealListKinds() throws {
        for (destination, expected) in [
            (NativeRouteDestinationIdentifier.topicsBrowse, ProductEvent.ReadingList.topics),
            (.sourcesBrowse, .sources), (.postsBrowse, .posts), (.feedVideos, .feedNews)
        ] {
            let model = try NativeRouteSurfaceViewModel(entry: entry(for: destination), client: makeClient())
            XCTAssertEqual(model.readingList, expected)
            XCTAssertEqual(model.readingQuery, [nil, nil, model.postTimeRange.rawValue, "false", nil])
        }
    }
}

extension RSSFeedListViewModelTests {
    func testReaderImpressionPositionsCountOnlyDisplayedPeers() async throws {
        let path = "/api/v1/feeds/rss_feed_items/any"
        CannedFeedURLProtocol.handlers[path] = (
            makeFeedPage(
                ids: ["first", "last"], hasMore: false,
                rssFeedItemIds: ["first", "second", "third", "last"],
                storyIds: ["first": "story"], storyRelatedIds: ["story": ["second", "third"]]
            ), 200
        )
        let model = makeViewModel()
        await model.load()
        let last = try XCTUnwrap(model.feedRows.last?.id)
        let related = try XCTUnwrap(model.relatedArticles(rssFeedItemId: "first"))
        XCTAssertEqual(model.impressionPositions[last], 1)
        related.isExpanded = true
        XCTAssertEqual(model.impressionPositions[last], 3)
        model.hiddenItemIds.insert("third")
        XCTAssertEqual(model.impressionPositions[last], 2)
        related.isExpanded = false
        XCTAssertEqual(model.impressionPositions[last], 1)
    }
}
