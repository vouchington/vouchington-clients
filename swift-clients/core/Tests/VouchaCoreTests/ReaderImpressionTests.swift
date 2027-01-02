import Foundation
@testable import VouchaAPI
import XCTest

final class ReaderImpressionTests: XCTestCase {
    func testEachReadingListSendsOnlyItsWebFieldsInTheExistingBatch() throws {
        let scope = UUID().uuidString
        let item = UUID().uuidString
        let lists: [(ProductEvent.ReadingList, String, String, String?)] = [
            (.news, "news", "rss_feed_item", nil),
            (.feedNews, "feed_news", "rss_feed_item", nil),
            (.topicNews(scope), "topic_news", "rss_feed_item", scope),
            (.communityNews(scope), "community_news", "rss_feed_item", scope),
            (.posts, "posts", "post", nil),
            (.feedPosts, "feed_posts", "post", nil),
            (.topicPosts(scope), "topic_posts", "post", scope),
            (.communityPosts(scope), "community_posts", "post", scope),
            (.profilePosts(scope), "profile_posts", "post", scope),
            (.topics, "topics", "topic", nil),
            (.sources, "sources", "rss_feed", nil),
            (.communities, "communities", "community", nil)
        ]
        for (position, list) in lists.enumerated() {
            let event = try XCTUnwrap(ProductEvent(impression: list.0, itemId: item, position: position))
            var expected: [String: Any] = [
                "type": "impression", "list_kind": list.1, "item_kind": list.2,
                "item_id": item, "position": position
            ]
            expected["list_id"] = list.3
            assertEndpoint(.productEvents([event]), method: .POST, path: "/api/v1/events", body: ["events": [expected]])
        }
    }

    func testRejectsSlugsAndInvalidPositions() {
        let item = UUID().uuidString
        XCTAssertNil(ProductEvent(impression: .posts, itemId: item, position: -1))
        XCTAssertNil(ProductEvent(impression: .posts, itemId: "title", position: 0))
        XCTAssertNil(ProductEvent(impression: .topicPosts("slug"), itemId: item, position: 0))
    }
}
