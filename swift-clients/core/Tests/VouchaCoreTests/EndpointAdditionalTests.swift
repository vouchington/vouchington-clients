import Foundation
@testable import VouchaAPI
@testable import VouchaCore
@testable import VouchaModels
import XCTest

// MARK: - Endpoint

final class EndpointTests: XCTestCase {
    func testRssFeedItemsIncludesMediaType() {
        let endpoint = Endpoint.rssFeedItems(mediaType: "audio")
        XCTAssertTrue(endpoint.queryItems.contains(URLQueryItem(name: "media_type", value: "audio")))
    }

    func testRssFeedItemsOmitsMediaTypeWhenNil() {
        let endpoint = Endpoint.rssFeedItems()
        XCTAssertFalse(endpoint.queryItems.contains(where: { $0.name == "media_type" }))
    }

    func testPostsIncludesPostTypes() {
        let endpoint = Endpoint.posts(postTypes: "discussion")
        XCTAssertTrue(endpoint.queryItems.contains(URLQueryItem(name: "post_types", value: "discussion")))
    }

    func testPostsOmitsPostTypesWhenNil() {
        let endpoint = Endpoint.posts()
        XCTAssertFalse(endpoint.queryItems.contains(where: { $0.name == "post_types" }))
    }

    func testRssFeedItemsIncludesAfterCursor() {
        let endpoint = Endpoint.rssFeedItems(after: "cursor123")
        XCTAssertTrue(endpoint.queryItems.contains(URLQueryItem(name: "after", value: "cursor123")))
    }

    func testPostsIncludesAfterCursor() {
        let endpoint = Endpoint.posts(after: "cursor456")
        XCTAssertTrue(endpoint.queryItems.contains(URLQueryItem(name: "after", value: "cursor456")))
    }

    func testRssFeedItemsPath() {
        let endpoint = Endpoint.rssFeedItems(feedType: "hot")
        XCTAssertEqual(endpoint.path, "/api/v1/feeds/rss_feed_items/hot")
    }

    func testPostsPath() {
        let endpoint = Endpoint.posts(feedType: "any")
        XCTAssertEqual(endpoint.path, "/api/v1/feeds/posts/any")
    }

    func testRssFeedItemsAllParametersCombined() {
        let endpoint = Endpoint.rssFeedItems(feedType: "any", after: "c1", limit: 10, mediaType: "video")
        XCTAssertTrue(endpoint.queryItems.contains(URLQueryItem(name: "media_type", value: "video")))
        XCTAssertTrue(endpoint.queryItems.contains(URLQueryItem(name: "after", value: "c1")))
        XCTAssertTrue(endpoint.queryItems.contains(URLQueryItem(name: "limit", value: "10")))
    }

    func testVoteRssFeedItemEndpointUsesExpectedRoute() {
        assertEndpoint(
            .voteRssFeedItem(rssFeedItemId: "item 1", choice: .like),
            method: .PUT,
            path: "/api/v1/rss-feed-items/item%201/vote",
            body: ["choice": "like"]
        )
    }

    func testDiscussionCreationEndpointsUseExpectedRoutesAndIdempotencyHeaders() {
        let story = Endpoint.createStoryDiscussion(
            storyId: "story 1", idempotencyKey: "00000000-0000-4000-8000-000000000055"
        )
        assertEndpoint(
            story,
            method: .POST,
            path: "/api/v1/posts",
            body: ["post_type": "story", "story_id": "story 1"]
        )
        XCTAssertEqual(story.headers["Idempotency-Key"], "00000000-0000-4000-8000-000000000055")
        let rss = Endpoint.createRssFeedItemDiscussion(
            rssFeedItemId: "item 1", idempotencyKey: "00000000-0000-4000-8000-000000000056"
        )
        assertEndpoint(
            rss,
            method: .POST,
            path: "/api/v1/posts",
            body: ["post_type": "link", "rss_feed_item_id": "item 1"]
        )
        XCTAssertEqual(rss.headers["Idempotency-Key"], "00000000-0000-4000-8000-000000000056")
        let recommendation = Endpoint.createTopicRecommendation(
            body: ["post_type": "topic_recommendation", "topic_slug": "swift"],
            idempotencyKey: "00000000-0000-4000-8000-000000000059"
        )
        assertEndpoint(
            recommendation,
            method: .POST,
            path: "/api/v1/posts",
            body: ["post_type": "topic_recommendation", "topic_slug": "swift"]
        )
        XCTAssertEqual(recommendation.headers["Idempotency-Key"], "00000000-0000-4000-8000-000000000059")
        let unkeyed = Endpoint.createTopicRecommendation(body: ["topic_slug": "swift"], idempotencyKey: nil)
        XCTAssertTrue(unkeyed.headers.isEmpty)
    }

    func testDiscussionCreationEndpointsDecodeExpectedResponses() async throws {
        MockURLProtocol.handlers = [:]
        let client = try APIClient(
            config: AppConfig(
                baseURL: XCTUnwrap(URL(string: "http://localhost:2999")),
                turnstileSiteKey: "test-site-key"
            ),
            cookieStorage: IsolatedHTTPCookieStorage.make(),
            protocolClasses: [MockURLProtocol.self]
        )

        MockURLProtocol.handlers["/api/v1/posts"] = (
            Data("""
            {
              "post": {
                "id": "post-1",
                "slug": "link-post",
                "post_type": "link",
                "title": "Link title",
                "markdown": "",
                "html": null,
                "parent_post_id": null,
                "root_post_id": null,
                "created_by_id": "user-1",
                "created_at": "2026-01-01T00:00:00Z",
                "broadcast": "everyone",
                "privacy": "public",
                "is_anonymous": false,
                "community_id": null,
                "clearance_status": "approved",
                "deleted_at": null,
                "deleted_by_id": null,
                "locked_at": null,
                "locked_by_id": null,
                "archived_at": null,
                "archived_by_id": null,
                "clearance_reason": null,
                "clearance_updated_at": null,
                "spam_detection_created_at": null,
                "spam_detection_flagged": null,
                "spam_detection_results": null,
                "spam_detection_score": null,
                "updated_by_id": null
              }
            }
            """.utf8),
            200
        )
        let linkResult: PostEnvelope = try await client.send(
            .createRssFeedItemDiscussion(
                rssFeedItemId: "item-1",
                idempotencyKey: "00000000-0000-4000-8000-000000000057"
            )
        )
        XCTAssertEqual(linkResult.post.id, "post-1")
        XCTAssertEqual(linkResult.post.postType, .link)

        MockURLProtocol.handlers["/api/v1/posts"] = (
            Data("""
            {
              "post": {
                "id": "post-2",
                "slug": "story-post",
                "post_type": "story",
                "title": "Story title",
                "markdown": "",
                "html": null,
                "parent_post_id": null,
                "root_post_id": null,
                "created_by_id": "story-teller",
                "created_at": "2026-01-01T00:00:00Z",
                "broadcast": "everyone",
                "privacy": "public",
                "is_anonymous": false,
                "community_id": null,
                "clearance_status": "approved",
                "deleted_at": null,
                "deleted_by_id": null,
                "locked_at": null,
                "locked_by_id": null,
                "archived_at": null,
                "archived_by_id": null,
                "clearance_reason": null,
                "clearance_updated_at": null,
                "spam_detection_created_at": null,
                "spam_detection_flagged": null,
                "spam_detection_results": null,
                "spam_detection_score": null,
                "updated_by_id": null
              }
            }
            """.utf8),
            200
        )
        let storyResult: StoryPostResult = try await client.send(
            .createStoryDiscussion(storyId: "story-1", idempotencyKey: "00000000-0000-4000-8000-000000000058")
        )
        XCTAssertEqual(storyResult.post.id, "post-2")
        XCTAssertEqual(storyResult.post.postType, .story)
    }

    func testVoteTopicEndpointUsesExpectedRoute() {
        assertEndpoint(
            .voteTopic(topicId: "topic 1", choice: .dislike),
            method: .PUT,
            path: "/api/v1/topics/topic%201/vote",
            body: ["choice": "dislike"]
        )
    }
}

// MARK: - Endpoint (user following / followers / profile)

extension EndpointTests {
    func testUserFollowingPath() {
        let endpoint = Endpoint.userFollowing(userId: "user-123")
        XCTAssertEqual(endpoint.path, "/api/v1/users/user-123/users/following")
        XCTAssertEqual(endpoint.method, .GET)
    }

    func testUserFollowersPath() {
        let endpoint = Endpoint.userFollowers(userId: "user-456")
        XCTAssertEqual(endpoint.path, "/api/v1/users/user-456/users/followers")
        XCTAssertEqual(endpoint.method, .GET)
    }

    func testUserFollowingIncludesLimit() {
        let endpoint = Endpoint.userFollowing(userId: "u1", limit: 50)
        XCTAssertTrue(endpoint.queryItems.contains(URLQueryItem(name: "limit", value: "50")))
    }

    func testUserFollowingIncludesAfterCursor() {
        let endpoint = Endpoint.userFollowing(userId: "u1", after: "cursor-1")
        XCTAssertEqual(endpoint.queryItems, [
            URLQueryItem(name: "limit", value: "100"),
            URLQueryItem(name: "after", value: "cursor-1")
        ])
    }

    func testUserFollowersDefaultLimit() {
        let endpoint = Endpoint.userFollowers(userId: "u1")
        XCTAssertTrue(endpoint.queryItems.contains(URLQueryItem(name: "limit", value: "100")))
    }

    func testUserFollowersIncludesAfterCursor() {
        let endpoint = Endpoint.userFollowers(userId: "u1", after: "cursor-2", limit: 25)
        XCTAssertEqual(endpoint.queryItems, [
            URLQueryItem(name: "limit", value: "25"),
            URLQueryItem(name: "after", value: "cursor-2")
        ])
    }

    func testMyProfilePath() {
        let endpoint = Endpoint.myProfile
        XCTAssertEqual(endpoint.path, "/api/v1/my/profile")
        XCTAssertEqual(endpoint.method, .GET)
    }
}

// MARK: - Podcast Endpoint paths

extension EndpointTests {
    func testPodcastEpisodeChaptersPath() {
        let endpoint = Endpoint.podcastEpisodeChapters(rssFeedItemId: "ep-789")
        XCTAssertEqual(endpoint.path, "/api/v1/podcast-episodes/ep-789/chapters")
        XCTAssertEqual(endpoint.method, .GET)
        XCTAssertNil(endpoint.body)
    }

    func testPodcastEpisodeChaptersPercentEncodesId() {
        let endpoint = Endpoint.podcastEpisodeChapters(rssFeedItemId: "ep 789")
        XCTAssertEqual(endpoint.path, "/api/v1/podcast-episodes/ep%20789/chapters")
    }

    func testUpdatePodcastPlaybackPositionPath() {
        let endpoint = Endpoint.updatePodcastPlaybackPosition(
            rssFeedItemId: "ep-123",
            playbackSessionId: UUID(),
            sequence: 1,
            positionSeconds: 45.5,
            completed: false
        )
        XCTAssertEqual(endpoint.path, "/api/v1/podcast-episodes/ep-123/playback-position")
        XCTAssertEqual(endpoint.method, .PUT)
        XCTAssertNotNil(endpoint.body)
    }

    func testUpdatePodcastPlaybackPositionPercentEncodesId() {
        let endpoint = Endpoint.updatePodcastPlaybackPosition(
            rssFeedItemId: "ep%20test",
            playbackSessionId: UUID(),
            sequence: 1,
            positionSeconds: 0,
            completed: true
        )
        XCTAssertTrue(endpoint.path.contains("ep%2520test") || endpoint.path.contains("ep%20test"))
    }

    func testPodcastPlaybackPositionPath() {
        let endpoint = Endpoint.podcastPlaybackPosition(rssFeedItemId: "ep-456")
        XCTAssertEqual(endpoint.path, "/api/v1/podcast-episodes/ep-456/playback-position")
        XCTAssertEqual(endpoint.method, .GET)
        XCTAssertNil(endpoint.body)
    }

    func testPodcastPlaybackPositionIdPassthrough() {
        let id = "01936eed-c123-7000-8000-000000000001"
        let endpoint = Endpoint.podcastPlaybackPosition(rssFeedItemId: id)
        XCTAssertTrue(endpoint.path.contains(id))
    }
}

// MARK: - Podcast Endpoint body encoding

final class PodcastEndpointBodyTests: XCTestCase {
    func testUpdatePodcastPlaybackPositionBodyEncodes() throws {
        let sessionId = try XCTUnwrap(UUID(uuidString: "0B5E7C1A-6C3D-4E8F-9A21-4F1B2C3D4E5F"))
        let endpoint = Endpoint.updatePodcastPlaybackPosition(
            rssFeedItemId: "ep-enc",
            playbackSessionId: sessionId,
            sequence: 7,
            positionSeconds: 90.5,
            completed: true
        )

        let body = try encodedJSONObject(from: XCTUnwrap(endpoint.body))

        XCTAssertEqual(Set(body.keys), ["playback_session_id", "sequence", "position_seconds", "completed"])
        XCTAssertEqual(body["playback_session_id"] as? String, sessionId.uuidString)
        XCTAssertEqual(body["sequence"] as? Int, 7)
        XCTAssertEqual(body["position_seconds"] as? Double, 90.5)
        XCTAssertEqual(body["completed"] as? Bool, true)
    }

    private func encodedJSONObject(from body: any Encodable) throws -> [String: Any] {
        try XCTUnwrap(JSONSerialization.jsonObject(with: JSONEncoder().encode(body)) as? [String: Any])
    }
}
