#if os(macOS)
    import AppKit
    import SwiftUI
#endif
import Foundation
import ViewInspector
@testable import VouchaAPI
@testable import VouchaFeatures
import VouchaLocalization
import XCTest

@MainActor
final class InlineNewsReaderTests: NativeRouteSurfaceViewModelTestCase {
    private let batch = "/api/v1/bookmarks/batch"
    private let identity = "/api/v1/my/identity"

    private func makeReader() async throws -> InlineNewsReader {
        CannedFeedURLProtocol.handlers[identity] = (PrivateUserTestFixture.identityEnvelope(id: "reader"), 200)
        let reader = try InlineNewsReader(client: makeClient(), viewer: "reader")
        reader.receive(limit: 3, bookmarks: nil)
        await reader.enable()
        return reader
    }

    func testManualUndoRetainsItsReasonAndDeadlineOnlyOnTheAffectedArticle() async throws {
        let reader = try await makeReader()
        let path = "/api/v1/bookmarks/rss_feed_item/a/read"
        let article = InlineArticle(id: "a", html: nil, summary: nil, reader: reader, scroll: InlineScrollIntent())
        reader.receive(limit: 3, bookmarks: ["a": ["read": true]])
        let locale = Locale.current
        let body = Data(#"{"error":{"code":"STAFF_MFA_REQUIRED","message":"private"}}"#.utf8)
        CannedFeedURLProtocol.handlers[path] = (body, 403)
        await reader.markUnread("a")
        XCTAssertNoThrow(try article.inspect().find(text: UiMessages.string(.sharedStaffMfaBannerBody, locale: locale)))
        XCTAssertThrowsError(try article.inspect().find(text: "private"))

        CannedFeedURLProtocol.handlers[path] = (Data(#"{"retry_after_seconds":90}"#.utf8), 429)
        await reader.markUnread("a")
        XCTAssertNoThrow(try article.inspect().find(text: UiMessages.string(
            .sharedRateLimitRetryLater,
            locale: locale
        )))
        let deadline = try XCTUnwrap(reader.refusals["a"]?.retryAt)
        let wait = UiMessages.date(deadline, time: .standard, locale: locale, timeZone: .current)
        let retry = UiMessages.string(.sharedContributionRetryAt, parameters: ["wait": wait], locale: locale)
        XCTAssertNoThrow(try article.inspect().find(text: retry))
        XCTAssertNil(reader.refusals["b"])
        XCTAssertTrue(reader.read.contains("a"))

        CannedFeedURLProtocol.handlers[path] = (Data(#"{"user_error_text":"Check your plan."}"#.utf8), 422)
        await reader.markUnread("a")
        XCTAssertNoThrow(try article.inspect().find(text: "Check your plan."))
        XCTAssertThrowsError(try article.inspect().find(text: retry))
        CannedFeedURLProtocol.handlers[path] = (Data(), 204)
        await reader.markUnread("a")
        XCTAssertNil(reader.refusals["a"])
        XCTAssertFalse(reader.failed.contains("a"))
    }

    func testArticleShowsFailedUndoAndDisablesRetryUntilTheDeleteCompletes() async throws {
        let reader = try await makeReader()
        let path = "/api/v1/bookmarks/rss_feed_item/a/read"
        let article = InlineArticle(id: "a", html: nil, summary: nil, reader: reader, scroll: InlineScrollIntent())
        XCTAssertThrowsError(try article.inspect().find(button: "Mark unread"))
        reader.receive(limit: 3, bookmarks: ["a": ["read": true]])
        CannedFeedURLProtocol.handlers[path] = (Data(), 503)
        await reader.markUnread("a")
        let error = UiMessages.string(.extractedMyFediverseFollowingSaveFailed, locale: .current)
        XCTAssertNoThrow(try article.inspect().find(text: error))

        CannedFeedURLProtocol.handlers[path] = (Data(), 204)
        CannedFeedURLProtocol.suspendResponse(path: path)
        defer { CannedFeedURLProtocol.releaseResponse(path: path) }
        let barrier = CannedFeedURLProtocol.requestBarrier(path: path, method: "DELETE")
        let saved = expectation(description: "Article is unread")
        reader.onChange = { id, read in
            XCTAssertEqual(id, "a")
            XCTAssertFalse(read)
            saved.fulfill()
        }
        try article.inspect().find(button: "Mark unread").tap()
        _ = try await barrier.wait()
        reader.resetPageReads()
        XCTAssertTrue(try article.inspect().find(button: "Mark unread").isDisabled())
        CannedFeedURLProtocol.releaseResponse(path: path)
        await fulfillment(of: [saved], timeout: 2)
        XCTAssertThrowsError(try article.inspect().find(button: "Mark unread"))
        XCTAssertThrowsError(try article.inspect().find(text: error))
    }

    #if os(macOS)
        func testScrollbarIntentRequiresTheMountedListAndUserInitiatedScroll() {
            let scroll = InlineScrollIntent()
            let region = InlineWheelInput.Region(frame: CGRect(x: 0, y: 0, width: 200, height: 200))
            let window = NSWindow(contentRect: region.frame, styleMask: .borderless, backing: .buffered, defer: true)
            let feed = NSScrollView(frame: region.frame)
            let anchor = NSHostingView(rootView: InlineFeedAnchor(scroll: scroll))
            anchor.frame = CGRect(x: 0, y: 0, width: 200, height: 800)
            feed.documentView = anchor
            region.scroll = scroll
            region.addSubview(feed)
            window.contentView = region
            defer { window.contentView = nil }
            anchor.layoutSubtreeIfNeeded()
            XCTAssertTrue(scroll.feed === feed)
            feed.contentView.scroll(to: CGPoint(x: 0, y: 100))
            NotificationCenter.default.post(name: NSScrollView.didLiveScrollNotification, object: NSScrollView())
            XCTAssertFalse(scroll.passed(from: 10, to: 0, height: 200))
            NotificationCenter.default.post(name: NSScrollView.didLiveScrollNotification, object: feed)
            XCTAssertTrue(scroll.passed(from: 10, to: 0, height: 200))
        }

        func testForwardKeyboardIntentRequiresFocusInsideTheSameFeedWindow() throws {
            final class Focusable: NSView {
                override var acceptsFirstResponder: Bool {
                    true
                }
            }
            let region = InlineWheelInput.Region(frame: CGRect(x: 0, y: 0, width: 200, height: 200))
            let window = NSWindow(contentRect: region.frame, styleMask: .borderless, backing: .buffered, defer: false)
            let other = NSWindow(contentRect: region.frame, styleMask: .borderless, backing: .buffered, defer: false)
            let feed = NSScrollView(frame: region.frame)
            let target = Focusable(frame: CGRect(x: 0, y: 0, width: 200, height: 800))
            feed.documentView = target
            region.addSubview(feed)
            let outside = Focusable()
            region.addSubview(outside)
            window.contentView = region
            defer { window.contentView = nil }
            func key(_ text: String, in source: NSWindow) throws -> NSEvent {
                try XCTUnwrap(NSEvent.keyEvent(
                    with: .keyDown, location: .zero, modifierFlags: [], timestamp: 0,
                    windowNumber: source.windowNumber, context: nil, characters: text,
                    charactersIgnoringModifiers: text, isARepeat: false, keyCode: 0
                ))
            }
            for input in ["\u{F72D}", "\u{F701}", "\u{F72B}", " "] {
                let scroll = InlineScrollIntent()
                region.scroll = scroll
                scroll.feed = feed
                XCTAssertTrue(window.makeFirstResponder(outside))
                try region.recordKey(key(input, in: window))
                XCTAssertTrue(window.makeFirstResponder(target))
                try region.recordKey(key(input, in: other))
                try region.recordKey(key("\u{F700}", in: window))
                XCTAssertFalse(scroll.passed(from: 10, to: 0, height: 200))
                try region.recordKey(key(input, in: window))
                XCTAssertFalse(scroll.passed(from: 10, to: 0, height: 200))
                let before = feed.contentView.bounds.minY
                feed.contentView.scroll(to: CGPoint(x: 0, y: before > 100 ? before - 20 : before + 20))
                XCTAssertTrue(scroll.passed(from: 10, to: 0, height: 200))
            }
        }

        func testWheelIntentIsLimitedToForwardMovementInTheMountedFeed() {
            let scroll = InlineScrollIntent()
            let region = InlineWheelInput.Region(frame: CGRect(x: 0, y: 0, width: 200, height: 200))
            let window = NSWindow(contentRect: region.frame, styleMask: .borderless, backing: .buffered, defer: true)
            region.scroll = scroll
            window.contentView = region
            let point = CGPoint(x: 20, y: 20)
            region.record(window: nil, point: point, delta: -1)
            region.record(window: window, point: point, delta: 1)
            region.record(window: window, point: CGPoint(x: 220, y: 20), delta: -1)
            XCTAssertFalse(scroll.passed(from: 10, to: 0, height: 200))
            region.record(window: window, point: point, delta: -1)
            XCTAssertTrue(scroll.passed(from: 10, to: 0, height: 200))
            window.contentView = nil
        }
    #endif

    func testOnlyPreviouslyVisibleEndsPassedByForwardScrollingCount() {
        let intent = InlineScrollIntent()
        XCTAssertFalse(intent.passed(from: 12, to: -1, height: 400))
        intent.moved()
        intent.continueMovement()
        XCTAssertFalse(intent.passed(from: -8, to: 1, height: 400))
        XCTAssertFalse(intent.passed(from: 401, to: 0, height: 400))
        XCTAssertFalse(intent.passed(from: 300, to: -320, height: 400))
        XCTAssertTrue(intent.passed(from: 300, to: 0, height: 400))
    }

    func testExitFlushLimitsDeduplicatesAndSplitsOnlyUnsavedIds() async throws {
        let reader = try await makeReader()
        CannedFeedURLProtocol.setResponseHeaders(["X-Bookmark-Batch-Limit": "1"], path: batch)
        CannedFeedURLProtocol.queuedHandlers[batch] = [
            (Data(#"{"entity_ids":["a","b","c"]}"#.utf8), 200, 0),
            (Data(), 422, 0),
            (Data(#"{"entity_ids":["d"]}"#.utf8), 200, 0),
            (Data(#"{"entity_ids":[]}"#.utf8), 200, 0)
        ]
        for id in ["a", "a", "b", "c", "d", "e"] {
            reader.passed(id)
        }
        await reader.flush()?.value
        let writes = CannedFeedURLProtocol.capturedRequests.filter { $0.url.path == batch }
        XCTAssertEqual(writes.count, 4)
        XCTAssertTrue(writes.allSatisfy { $0.method == "PUT" && $0.expectedViewer == "reader" })
        XCTAssertEqual(try writes.map { write in
            let data = try XCTUnwrap(write.body?.data(using: .utf8))
            let body = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
            XCTAssertEqual(body["entity_type"] as? String, "rss_feed_item")
            XCTAssertEqual(body["predicate"] as? String, "read")
            return try XCTUnwrap(body["entity_ids"] as? [String])
        }, [["a", "b", "c"], ["d", "e"], ["d"], ["e"]])
        XCTAssertEqual(reader.read, ["a", "b", "c", "d"])
        XCTAssertEqual(reader.failed, ["e"])
    }

    func testUnreadSuppressesRepeatedScrollAndStalePageUntilReopen() async throws {
        let reader = try await makeReader()
        let marks = ["a": ["read": true]]
        reader.receive(limit: 3, bookmarks: marks)
        CannedFeedURLProtocol.handlers["/api/v1/bookmarks/rss_feed_item/a/read"] = (Data(), 204)
        await reader.markUnread("a")
        reader.resetPageReads()
        reader.receive(limit: 3, bookmarks: marks)
        reader.passed("a")
        XCTAssertNil(reader.flush())
        XCTAssertTrue(reader.read.isEmpty)
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods.last, "DELETE")
    }

    private func loadedFeed() async throws -> RSSFeedListViewModel {
        let vm = try RSSFeedListViewModel(client: makeClient(), contentType: .news)
        let fixture = ApiFixtureLoader.data("native.rss-feed-items.hacker-news.list")
        var page = try XCTUnwrap(JSONSerialization.jsonObject(with: fixture) as? [String: Any])
        page["bookmarks"] = nil
        page["bookmark_batch_limit"] = 3
        page["rss_feed_item_content_html"] = ["item-1": "<p>Inline story</p>"]
        CannedFeedURLProtocol.handlers[vm.feedEndpoint(after: nil).path] = try (
            JSONSerialization.data(withJSONObject: page), 200
        )
        CannedFeedURLProtocol.handlers[identity] = (PrivateUserTestFixture.identityEnvelope(id: "reader"), 200)
        CannedFeedURLProtocol.handlers[batch] = (Data(#"{"entity_ids":["item-1"]}"#.utf8), 200)
        await vm.load(for: .signedIn(userId: "reader"))
        return vm
    }

    func testRefreshDropsOldReadsButKeepsOverlappingWritesInEitherOrder() async throws {
        for pageFirst in [true, false] {
            let vm = try await loadedFeed()
            let path = vm.feedEndpoint(after: nil).path
            vm.inlineMode = true
            await vm.startReader()
            let reader = try XCTUnwrap(vm.reader)
            CannedFeedURLProtocol.suspendResponse(path: batch)
            CannedFeedURLProtocol.suspendResponse(path: path)
            defer {
                CannedFeedURLProtocol.releaseResponse(path: batch)
                CannedFeedURLProtocol.releaseResponse(path: path)
            }
            let saving = CannedFeedURLProtocol.requestBarrier(path: batch, method: "PUT")
            reader.passed("item-1")
            let write = try XCTUnwrap(reader.flush())
            _ = try await saving.wait()
            let loading = CannedFeedURLProtocol.requestBarrier(path: path, method: "GET")
            let reload = Task { await vm.reload() }
            _ = try await loading.wait()
            if pageFirst {
                CannedFeedURLProtocol.releaseResponse(path: path)
                await reload.value
            }
            CannedFeedURLProtocol.releaseResponse(path: batch)
            await write.value
            CannedFeedURLProtocol.releaseResponse(path: path)
            await reload.value
            XCTAssertEqual(reader.read, ["item-1"])
            await vm.reload()
            XCTAssertTrue(reader.read.isEmpty)
            reader.passed("item-1")
            XCTAssertEqual(reader.saving, ["item-1"])
            await reader.flush()?.value
        }
    }

    func testCompactLoadDoesNotMarkAndExitFlushesToTheOriginalViewer() async throws {
        let vm = try await loadedFeed()
        await vm.startReader()
        XCTAssertNil(vm.reader)
        XCTAssertEqual(vm.articleHtml["item-1"], "<p>Inline story</p>")
        vm.inlineMode = true
        await vm.startReader()
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(batch), 0)
        CannedFeedURLProtocol.suspendResponse(path: batch)
        defer { CannedFeedURLProtocol.releaseResponse(path: batch) }
        let barrier = CannedFeedURLProtocol.requestBarrier(path: batch, method: "PUT")
        let reader = try XCTUnwrap(vm.reader)
        reader.passed("item-1")
        vm.stopReader()
        let request = try await barrier.wait()
        XCTAssertEqual(request.expectedViewer, "reader")
        XCTAssertFalse(reader.enabled)
        await vm.startReader()
        XCTAssertTrue(reader === vm.reader)
        reader.passed("item-1")
        XCTAssertNil(reader.flush())
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(batch), 1)
        XCTAssertEqual(vm.items.map(\.id), ["item-1"])
    }

    func testEqualOrLargerLimitDoesNotResubmitAndReopeningAllowsANewRead() async throws {
        let reader = try await makeReader()
        CannedFeedURLProtocol.setResponseHeaders(["X-Bookmark-Batch-Limit": "2"], path: batch)
        CannedFeedURLProtocol.handlers[batch] = (Data(), 422)
        reader.passed("a")
        reader.passed("b")
        await reader.flush()?.value
        XCTAssertEqual(reader.failed, ["a", "b"])
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(batch), 1)
        reader.receive(limit: 1, bookmarks: ["a": ["read": true]])
        CannedFeedURLProtocol.handlers["/api/v1/bookmarks/rss_feed_item/a/read"] = (Data(), 204)
        await reader.markUnread("a")
        reader.close()
        await reader.enable()
        CannedFeedURLProtocol.handlers[batch] = (Data(#"{"entity_ids":["a"]}"#.utf8), 200)
        reader.passed("a")
        await reader.flush()?.value
        XCTAssertEqual(reader.read, ["a"])
        XCTAssertEqual(reader.failed, ["b"])
    }

    func testSuspendedAndChangedViewersCannotWrite() async throws {
        for data in [
            PrivateUserTestFixture.identityEnvelope(id: "other"),
            PrivateUserTestFixture.identityEnvelope(id: "reader", overrides: ["suspended_at": "2026-01-01T00:00:00Z"])
        ] {
            CannedFeedURLProtocol.handlers[identity] = (data, 200)
            let reader = try InlineNewsReader(client: makeClient(), viewer: "reader")
            reader.receive(limit: 3, bookmarks: nil)
            await reader.enable()
            reader.passed("a")
            XCTAssertNil(reader.flush())
        }
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(batch), 0)
    }
}
