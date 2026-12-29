import Foundation
import ViewInspector
@testable import VouchaAuth
import VouchaDesignSystem
@testable import VouchaFeatures
import XCTest

extension RSSFeedListViewModelTests {
    func testPersonalizedExpansionPreservesTheDeliveryAndMemberCursor() async throws {
        for hasPreview in [true, false] {
            let data = makeFeedPage(
                ids: ["primary"], hasMore: false,
                rssFeedItemIds: ["primary", "official", "followed", "other"],
                storyIds: ["primary": "story-1"],
                storyRelatedIds: hasPreview ? ["story-1": ["followed", "other"]] : [:],
                storyHasMore: true, storyEndCursor: "story-cursor+/="
            )
            var page = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
            page["story_expansions"] = [
                "story-1": ["item_ids": ["official", "primary", "followed", "missing", "official"]]
            ]
            let path = "/api/v1/feeds/rss_feed_items/any"
            let before = CannedFeedURLProtocol.capturedPathCount(path)
            CannedFeedURLProtocol.handlers[path] = try (JSONSerialization.data(withJSONObject: page), 200)
            let model = makeViewModel()
            await model.load()
            XCTAssertEqual(model.items.map(\.id), ["primary"])
            let related = try XCTUnwrap(model.relatedArticles(rssFeedItemId: "primary"))
            XCTAssertEqual(
                related.pagination.items.map(\.id),
                hasPreview
                    ? ["official", "followed", "other"] : ["official", "followed"]
            )
            XCTAssertEqual(related.pagination.hasMore, hasPreview)
            let playback = PodcastPlaybackController(
                client: model.client, sessionManager: SessionManager(client: model.client)
            )
            let view = RSSFeedListView(viewModel: model, playbackController: playback)
            let row = try XCTUnwrap(model.feedRows.first)
            let beforeExpansion = CannedFeedURLProtocol.capturedURLs
            try view.storyRelatedArticlesView(for: row).inspect().find(ViewType.Button.self).tap()
            let expanded = view.storyRelatedArticlesView(for: row)
            XCTAssertEqual(
                try expanded.inspect().findAll(ViewType.View<RssFeedItemCard>.self).count,
                hasPreview ? 3 : 2
            )
            XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), before + 1)
            XCTAssertEqual(CannedFeedURLProtocol.capturedURLs, beforeExpansion)
            if hasPreview {
                try await verifyMemberContinuation(model)
            } else {
                await model.loadMoreStoryArticles(rssFeedItemId: "primary")
                XCTAssertEqual(CannedFeedURLProtocol.capturedURLs, beforeExpansion)
            }
        }
    }

    private func verifyMemberContinuation(_ model: RSSFeedListViewModel) async throws {
        let path = "/api/v1/stories/story-1"
        CannedFeedURLProtocol.handlers[path] = (storyPage(ids: ["followed", "next"]), 200)
        let before = CannedFeedURLProtocol.capturedURLs.count

        await model.loadMoreStoryArticles(rssFeedItemId: "primary")

        let requests = CannedFeedURLProtocol.capturedURLs.dropFirst(before)
        XCTAssertEqual(requests.map(\.path), [path])
        let url = try XCTUnwrap(requests.first)
        let query = try XCTUnwrap(URLComponents(url: url, resolvingAgainstBaseURL: false)?.queryItems)
        XCTAssertEqual(query.filter { $0.name == "after" }.compactMap(\.value), ["story-cursor+/="])
        let related = try XCTUnwrap(model.relatedArticles(rssFeedItemId: "primary"))
        XCTAssertEqual(related.pagination.items.map(\.id), ["official", "followed", "other", "next"])
    }
}
