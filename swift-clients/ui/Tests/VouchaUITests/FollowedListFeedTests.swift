import Foundation
import SwiftUI
import ViewInspector
@testable import VouchaAPI
import VouchaDesignSystem
@testable import VouchaFeatures
import VouchaModels
import XCTest

@MainActor
final class FollowedListFeedTests: NativeRouteSurfaceViewModelTestCase {
    private let path = "/api/v1/lists/feed"
    private let unread = "/api/v1/bookmarks/rss_feed_item/item-1/read"

    private func makeFeed() throws -> FollowedListFeed {
        CannedFeedURLProtocol.handlers["/api/v1/my/identity"] = (PrivateUserTestFixture.identityEnvelope(), 200)
        return try FollowedListFeed(session: ListFollowSession(client: makeClient(), viewerId: "user-1"))
    }

    func testFeedContinuesPastHiddenItemsAndMarksUnreadOnlyAfterSuccess() async throws {
        let feed = try makeFeed()
        let data = ApiFixtureLoader.data("native.followed-list-feed.default")
        var hidden = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
        hidden["bookmarks"] = ["item-1": ["hide": true]]
        hidden["page_info"] = ["has_next_page": true, "end_cursor": "opaque/&"]
        CannedFeedURLProtocol.queuedHandlers[path] = try [
            (JSONSerialization.data(withJSONObject: hidden), 200, 0), (data, 200, 0)
        ]
        await feed.reload()
        let url = try XCTUnwrap(CannedFeedURLProtocol.capturedURLs.last)
        XCTAssertEqual(URLComponents(url: url, resolvingAgainstBaseURL: false)?.queryItems?.last?.value, "opaque/&")
        let row = try XCTUnwrap(feed.pages.items.first)
        XCTAssertEqual(feed.pages.items.count, 1)
        XCTAssertEqual(row.entry.listName, "Reading")
        XCTAssertTrue(row.read)
        var listId: String?
        var opened: String?
        let view = FollowedListFeedRows(feed: feed, showList: { listId = $0.listId }, navigate: { opened = $0 })
        try view.inspect().find(button: "Reading").tap()
        XCTAssertEqual(listId, row.entry.listId)
        XCTAssertNil(opened)
        let card = try view.inspect().find(RssFeedItemCard.self)
        try card.find(ViewType.Button.self, relation: .parent).tap()
        XCTAssertEqual(opened, "/news?rss_item=item-1")
        XCTAssertNoThrow(try view.inspect().find(button: "Mark unread"))
        XCTAssertFalse(feed.pages.hasMore)
        guard case let .article(article) = row.content else { return XCTFail("Missing article") }
        XCTAssertEqual(article.data?.title, "Saved article")
        CannedFeedURLProtocol.handlers[unread] = (Data(), 500)
        await feed.markUnread(row)
        XCTAssertTrue(feed.failures.contains(row.entry.entityId))
        XCTAssertEqual(feed.pages.items.first?.read, true)
        CannedFeedURLProtocol.handlers[unread] = (Data(), 204)
        await feed.markUnread(row)
        XCTAssertEqual(CannedFeedURLProtocol.capturedRequests.last?.method, "DELETE")
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.last?.path, unread)
        XCTAssertTrue(feed.failures.isEmpty)
        XCTAssertEqual(feed.pages.items.first?.read, false)
        XCTAssertThrowsError(try view.inspect().find(button: "Mark unread"))
    }

    func testArticleCardShowsVoteTotalsAndViewerSelection() async throws {
        let feed = try makeFeed()
        let data = ApiFixtureLoader.data("native.followed-list-feed.default")
        var page = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
        page["rss_feed_item_elections"] = ["item-1": ["votes_score_net": 2, "votes_count_up": 3, "votes_count_down": 1]]
        page["election_votes"] = ["item-1": ["__entity_type": "election_vote", "choice": "like"]]
        CannedFeedURLProtocol.handlers[path] = try (JSONSerialization.data(withJSONObject: page), 200)
        await feed.reload()
        let view = FollowedListFeedRows(feed: feed, showList: { _ in }, navigate: { _ in })
        let card = try view.inspect().find(RssFeedItemCard.self).actualView()
        XCTAssertEqual(card.election?.votesCountUp, 3)
        XCTAssertEqual(card.myVote, .like)
    }

    func testListDestinationsUseOnlyHydratedPostAndRootIdentifiers() throws {
        let data = ApiFixtureLoader.data("native.comments.post-detail.default")
        let envelope = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
        let post = try XCTUnwrap(envelope["post"] as? [String: Any])
        func route(_ type: String, id: String = "p1", root: String? = nil, kind: String? = nil) throws -> String? {
            var fields = post
            fields["post_type"] = type
            fields["id"] = id
            fields["root_post_id"] = root ?? NSNull() as Any
            fields["root_post_type"] = kind
            let wire = try JSONSerialization.data(withJSONObject: fields)
            return try FollowedFeedRow.postPath(APIClient.makeDecoder().decode(Post.self, from: wire))
        }

        XCTAssertEqual(try route("blog_post"), "/blog-post/p1")
        XCTAssertNil(try route("topic_recommendation"))
        XCTAssertNil(try route("story", id: "p1?next=evil"))
        XCTAssertNil(try route("comment"))
        XCTAssertNil(try route("comment", root: "r1"))
        XCTAssertNil(try route("comment", root: "p1", kind: "review"))
        XCTAssertNil(try route("comment", root: "r1/other", kind: "discussion"))
        XCTAssertNil(try route("comment", root: "r1", kind: "comment"))
        XCTAssertEqual(try route("comment", root: "r1", kind: "blog_post"), "/blog-post/r1/comment/p1")
    }

    func testPostUsesMetricsElectionAndViewerVoteFromItsOwnSidecars() async throws {
        let feed = try makeFeed()
        let data = ApiFixtureLoader.data("native.followed-list-feed.default")
        var page = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
        var entries = try XCTUnwrap(page["list_items"] as? [String: [String: Any]])
        let id = try XCTUnwrap(entries.keys.first)
        entries[id]?["item_type"] = "post"
        entries[id]?["entity_id"] = "p1"
        page.removeValue(forKey: "bookmarks")
        page["list_items"] = entries
        let detail = ApiFixtureLoader.data("native.comments.post-detail.default")
        let envelope = try XCTUnwrap(JSONSerialization.jsonObject(with: detail) as? [String: Any])
        var post = try XCTUnwrap(envelope["post"] as? [String: Any])
        post["id"] = "p1"
        post["post_type"] = "comment"
        post["root_post_type"] = "discussion"
        post["root_post_id"] = "root-1"
        page["posts"] = ["p1": post]
        page["posts_metrics"] = ["p1": [
            "count": ["descendants": 4, "children": 2],
            "count_capped": ["descendants": false, "children": false],
            "bookmarks_capped": ["save": false, "follow": false]
        ]]
        page["post_elections"] = ["p1": ["votes_score_net": 3, "votes_count_up": 4, "votes_count_down": 1]]
        page["election_votes"] = ["p1": ["__entity_type": "election_vote", "choice": "like"]]
        CannedFeedURLProtocol.handlers[path] = try (JSONSerialization.data(withJSONObject: page), 200)
        await feed.reload()
        guard case let .post(post) = feed.pages.items.first?.content else { return XCTFail("Missing post") }
        var opened: String?
        let view = FollowedListFeedRows(feed: feed, showList: { _ in }, navigate: { opened = $0 })
        let rendered = try view.inspect().find(PostCard.self)
        let card = try rendered.actualView()
        XCTAssertEqual(card.myVote, .like)
        try rendered.find(ViewType.Button.self, relation: .parent).tap()
        XCTAssertEqual(opened, "/discussion/root-1/comment/p1")
        XCTAssertEqual(card.post.id, post.id)
        XCTAssertEqual(post.metrics?.count.descendants, 4)
        XCTAssertEqual(post.election?.votesCountUp, 4)
        XCTAssertEqual(post.election?.myVote, .like)
    }

    func testUnreadRequiresSameViewerAndReloadRecoversFromFailure() async throws {
        let feed = try makeFeed()
        CannedFeedURLProtocol.handlers[path] = (Data(), 500)
        await feed.reload()
        XCTAssertNotNil(feed.pages.lastError)
        CannedFeedURLProtocol.handlers[path] = (ApiFixtureLoader.data("native.followed-list-feed.default"), 200)
        await feed.loadMore()
        let row = try XCTUnwrap(feed.pages.items.first)
        CannedFeedURLProtocol.handlers["/api/v1/my/identity"] = (
            PrivateUserTestFixture.identityEnvelope(id: "other"),
            200
        )
        await feed.markUnread(row)
        XCTAssertFalse(CannedFeedURLProtocol.capturedURLs.contains { $0.path == unread })
        XCTAssertEqual(feed.pages.items.first?.read, true)
    }
}
