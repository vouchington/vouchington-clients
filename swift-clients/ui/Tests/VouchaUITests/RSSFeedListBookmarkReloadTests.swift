import Foundation
@testable import VouchaFeatures
import XCTest

extension RSSFeedListViewModelTests {
    func testNewSessionForSameAccountCannotInheritPendingHide() async {
        let feed = "/api/v1/feeds/rss_feed_items/any"
        let hide = "/api/v1/bookmarks/rss_feed_item/item/hide"
        let vm = makeViewModel()
        CannedFeedURLProtocol.handlers[feed] = (makeFeedPage(ids: ["item"], hasMore: false), 200)
        await vm.load(for: .signedIn(userId: "viewer"))
        CannedFeedURLProtocol.handlers[hide] = (Data("{}".utf8), 500)
        CannedFeedURLProtocol.suspendResponse(path: hide)
        let toggle = Task { await vm.toggleHide(rssFeedItemId: "item") }
        let held = await CannedFeedURLProtocol.waitForSuspendedResponse(path: hide)
        XCTAssertTrue(held)
        vm.client.fenceSessionRequests()
        CannedFeedURLProtocol.handlers[feed] = (makeFeedPage(ids: ["fresh"], hasMore: false), 200)
        await vm.load(for: .signedIn(userId: "viewer"))
        CannedFeedURLProtocol.releaseResponse(path: hide)
        await toggle.value
        XCTAssertEqual(vm.items.map(\.id), ["fresh"])
        XCTAssertFalse(vm.isHidden(rssFeedItemId: "item"))
        XCTAssertTrue(vm.inFlightBookmarkKeys.isEmpty)
    }

    func testSaveAndUnsaveStayCurrentAcrossFilterReloadInEitherOrder() async throws {
        for saved in [true, false] {
            for writeFirst in [true, false] {
                try await checkSaveReload(saved: saved, writeFirst: writeFirst)
                CannedFeedURLProtocol.reset()
            }
        }
    }

    private func checkSaveReload(saved: Bool, writeFirst: Bool) async throws {
        let feed = "/api/v1/feeds/rss_feed_items/any"
        let save = "/api/v1/bookmarks/rss_feed_item/item/save"
        let vm = makeViewModel()
        CannedFeedURLProtocol.handlers[feed] = (
            makeFeedPage(ids: ["item"], hasMore: false, bookmarks: ["item": ["save": saved]]), 200
        )
        await vm.load(for: .signedIn(userId: "viewer"))
        CannedFeedURLProtocol.handlers[save] = (Data("{}".utf8), 200)
        CannedFeedURLProtocol.suspendResponse(path: save)
        defer { CannedFeedURLProtocol.discardPendingResponses() }
        let mutation = Task { await vm.toggleSave(rssFeedItemId: "item") }
        let held = await CannedFeedURLProtocol.waitForSuspendedResponse(path: save)
        XCTAssertTrue(held)
        if writeFirst { CannedFeedURLProtocol.suspendResponse(path: feed) }
        vm.unreadOnly = true
        if writeFirst {
            let pending = await CannedFeedURLProtocol.waitForSuspendedResponse(path: feed)
            XCTAssertTrue(pending)
            CannedFeedURLProtocol.releaseResponse(path: save)
            await mutation.value
            CannedFeedURLProtocol.releaseResponse(path: feed)
        }
        await vm.unreadFilterTask?.value
        XCTAssertEqual(vm.isSaved(rssFeedItemId: "item"), !saved)
        if !writeFirst {
            XCTAssertTrue(vm.inFlightBookmarkKeys.contains("item|save"))
            XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(save), 1)
            CannedFeedURLProtocol.releaseResponse(path: save)
            await mutation.value
        }
        XCTAssertEqual(vm.isSaved(rssFeedItemId: "item"), !saved)
        XCTAssertTrue(vm.inFlightBookmarkKeys.isEmpty)
    }

    func testPendingHideAcrossRefreshUsesFreshStoryOnFailureAndNoRowOnSuccess() async throws {
        for succeeds in [true, false] {
            for writeFirst in [true, false] {
                try await checkHideReload(succeeds: succeeds, writeFirst: writeFirst)
                CannedFeedURLProtocol.reset()
            }
        }
    }

    private func checkHideReload(succeeds: Bool, writeFirst: Bool) async throws {
        let feed = "/api/v1/feeds/rss_feed_items/any"
        let hide = "/api/v1/bookmarks/rss_feed_item/primary/hide"
        let vm = makeViewModel()
        CannedFeedURLProtocol.handlers[feed] = (
            makeFeedPage(
                ids: ["primary", "old"], hasMore: false, storyIds: ["primary": "story"],
                storyRelatedIds: ["story": ["old-peer"]]
            ), 200
        )
        await vm.load(for: .signedIn(userId: "viewer"))
        CannedFeedURLProtocol.handlers[hide] = (Data("{}".utf8), succeeds ? 200 : 500)
        CannedFeedURLProtocol.suspendResponse(path: hide)
        defer { CannedFeedURLProtocol.discardPendingResponses() }
        let mutation = Task { await vm.toggleHide(rssFeedItemId: "primary") }
        let pending = await CannedFeedURLProtocol.waitForSuspendedResponse(path: hide)
        XCTAssertTrue(pending)
        let page = makeFeedPage(
            ids: ["before", "primary", "after"], hasMore: false, storyIds: ["primary": "story"],
            storyRelatedIds: ["story": ["fresh-peer"]], storyHasMore: true, storyEndCursor: "fresh"
        )
        var response = try XCTUnwrap(JSONSerialization.jsonObject(with: page) as? [String: Any])
        response["rss_feed_item_embeds"] = ["fresh-peer": ["duration_seconds": 93]]
        CannedFeedURLProtocol.handlers[feed] = try (JSONSerialization.data(withJSONObject: response), 200)
        if writeFirst {
            CannedFeedURLProtocol.suspendResponse(path: feed)
            let refresh = Task { await vm.reload() }
            let held = await CannedFeedURLProtocol.waitForSuspendedResponse(path: feed)
            XCTAssertTrue(held)
            CannedFeedURLProtocol.releaseResponse(path: hide)
            await mutation.value
            XCTAssertTrue(vm.items.isEmpty)
            CannedFeedURLProtocol.releaseResponse(path: feed)
            await refresh.value
        } else {
            await vm.reload()
            XCTAssertEqual(vm.items.map(\.id), ["before", "after"])
            XCTAssertTrue(vm.isHidden(rssFeedItemId: "primary"))
            CannedFeedURLProtocol.releaseResponse(path: hide)
            await mutation.value
        }
        XCTAssertEqual(vm.isHidden(rssFeedItemId: "primary"), succeeds)
        XCTAssertTrue(vm.inFlightBookmarkKeys.isEmpty)
        if succeeds {
            XCTAssertEqual(vm.items.map(\.id), ["before", "after"])
            XCTAssertNil(vm.relatedArticles(rssFeedItemId: "primary"))
        } else {
            XCTAssertEqual(vm.items.map(\.id), ["before", "primary", "after"])
            let group = try XCTUnwrap(vm.relatedArticles(rssFeedItemId: "primary"))
            XCTAssertEqual(group.pagination.items.map(\.id), ["fresh-peer"])
            XCTAssertEqual(group.pagination.items.first?.durationSeconds, 93)
            XCTAssertEqual(group.pagination.endCursor, "fresh")
        }
    }
}
