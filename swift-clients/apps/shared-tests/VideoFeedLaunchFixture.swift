import Foundation
import XCTest

struct VideoFeedLaunchFixture {
    let feed: Data
    let identity: Data
    let title: String

    enum ValidationError: Error {
        case invalidVideoMedia
    }

    static func load() throws -> Self {
        let contract = try LaunchSmokeFixtures.manifest()
        let identity = try LaunchSmokeFixtures.fixtureData(
            id: "swift.my.identity.default",
            path: "/api/v1/my/identity",
            query: [:], root: contract.root, fixtures: contract.fixtures
        )
        let feed = try LaunchSmokeFixtures.fixtureData(
            id: "swift.integration.rss-feed-items.video",
            path: "/api/v1/feeds/rss_feed_items/any",
            query: ["limit": "20", "media_type": "video"], root: contract.root, fixtures: contract.fixtures
        )
        return try Self(feed: feed, identity: identity, title: videoTitle(in: feed))
    }

    static func videoTitle(in feed: Data) throws -> String {
        let body = try XCTUnwrap(JSONSerialization.jsonObject(with: feed) as? [String: Any])
        let results = try XCTUnwrap(body["results"] as? [[String: Any]])
        let itemID = try XCTUnwrap(results.first?["id"] as? String)
        let items = try XCTUnwrap(body["rss_feed_items"] as? [String: [String: Any]])
        let item = try XCTUnwrap(items[itemID])
        let data = try XCTUnwrap(item["data"] as? [String: Any])
        let title = try XCTUnwrap(data["title"] as? String)
        _ = try XCTUnwrap(title.isEmpty ? nil : title)
        guard item["media_type"] as? String == "video",
              let embeds = body["rss_feed_item_embeds"] as? [String: [String: Any]],
              let embed = embeds[itemID], embed["rss_feed_item_id"] as? String == itemID,
              embed["media_type"] as? String == "video",
              embed["video_platform"] as? String == "youtube",
              let videoID = embed["video_id"] as? String, !videoID.isEmpty
        else {
            throw ValidationError.invalidVideoMedia
        }
        return title
    }
}
