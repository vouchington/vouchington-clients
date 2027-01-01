import Foundation
@testable import VouchaFeatures
import XCTest

extension RSSFeedListViewModelTests {
    func testLateStoryPageDoesNotReapplyUnsaveOrUnhide() async throws {
        try await checkLateBookmarks(story: true)
    }

    func testLateFeedPageDoesNotReapplyUnsaveOrUnhide() async throws {
        try await checkLateBookmarks(story: false)
    }

    private func checkLateBookmarks(story: Bool) async throws {
        let feed = "/api/v1/feeds/rss_feed_items/any"
        let path = story ? "/api/v1/stories/story-1" : feed
        let save = "/api/v1/bookmarks/rss_feed_item/peer/save"
        let hide = "/api/v1/bookmarks/rss_feed_item/peer/hide"
        let vm = makeViewModel()
        CannedFeedURLProtocol.handlers[feed] = (
            makeFeedPage(
                ids: ["primary", "share"], hasMore: true, endCursor: "feed",
                resultEntityIds: ["primary", "peer"], rssFeedItemIds: ["primary", "peer"],
                bookmarks: ["peer": ["save": true, "hide": true]],
                storyIds: ["primary": "story-1"], storyRelatedIds: ["story-1": ["other"]],
                storyHasMore: true, storyEndCursor: "story", deliveryTypes: ["share": "share"]
            ), 200
        )
        await vm.load()
        XCTAssertTrue(vm.isSaved(rssFeedItemId: "peer"))
        XCTAssertTrue(vm.isHidden(rssFeedItemId: "peer"))
        let page = story ? storyPage(ids: ["peer"], bookmarkedItemId: "peer") :
            makeFeedPage(ids: ["peer"], hasMore: false, bookmarks: ["peer": ["save": true, "hide": true]])
        CannedFeedURLProtocol.handlers[path] = (page, 200)
        CannedFeedURLProtocol.handlers[save] = (Data("{}".utf8), 200)
        CannedFeedURLProtocol.handlers[hide] = (Data("{}".utf8), 200)
        let barrier = CannedFeedURLProtocol.requestBarrier(path: path, method: "GET")
        CannedFeedURLProtocol.suspendResponse(path: path)
        let loading = Task {
            if story {
                await vm.loadMoreStoryArticles(rssFeedItemId: "primary")
            } else {
                await vm.loadNextPage()
            }
        }
        defer { CannedFeedURLProtocol.discardPendingResponses() }
        _ = try await barrier.wait()
        await vm.toggleSave(rssFeedItemId: "peer")
        await vm.toggleHide(rssFeedItemId: "peer")
        CannedFeedURLProtocol.releaseResponse(path: path)
        await loading.value
        XCTAssertFalse(vm.isSaved(rssFeedItemId: "peer"))
        XCTAssertFalse(vm.isHidden(rssFeedItemId: "peer"))
        await vm.toggleSave(rssFeedItemId: "peer")
        XCTAssertEqual(
            CannedFeedURLProtocol.capturedRequests.filter { $0.url.path == save }.map(\.method),
            ["DELETE", "PUT"]
        )
    }
}
