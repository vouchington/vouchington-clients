import Foundation
@testable import VouchaAPI
import VouchaModels
import XCTest

final class UserProfileSharesTests: XCTestCase {
    func testSharesEscapesOneUserSegmentAndForwardsOpaqueContinuation() {
        let initial = Endpoint.userShares(userId: "user/a")
        XCTAssertEqual(initial.path, "/api/v1/users/user%2Fa/shares")
        XCTAssertEqual(initial.method, .GET)
        XCTAssertEqual(initial.queryItems, [URLQueryItem(name: "limit", value: "25")])
        let next = Endpoint.userShares(userId: "user/a", after: "opaque+/=")
        XCTAssertEqual(next.queryItems.last, URLQueryItem(name: "after", value: "opaque+/="))
    }

    func testSharesRequireAudienceAndAnExplicitNullableNote() throws {
        let payload = """
        {
          "shares_visibility":"mutual_followers",
          "results":[{
            "id":"70000000-0000-7000-8000-000000005542",
            "shared_at":"2026-05-12T10:00:00Z",
            "entity_type":"post",
            "entity_id":"70000000-0000-7000-8000-000000005541",
            "title":"Review",
            "note":null,
            "post_type":"review"
          }],
          "page_info":{"has_next_page":false}
        }
        """
        func decode(_ wire: String) throws -> UserProfileShares {
            try APIClient.makeDecoder().decode(UserProfileShares.self, from: Data(wire.utf8))
        }
        let page = try decode(payload)
        XCTAssertEqual(page.sharesVisibility, .mutualFollowers)
        let share = try XCTUnwrap(page.results.first)
        XCTAssertNil(share.note)
        let source = try XCTUnwrap(share.source)
        XCTAssertEqual(source.entityType, .post)
        XCTAssertEqual(source.postType, .review)
        XCTAssertNotEqual(share.id, source.entityId)
        XCTAssertThrowsError(try decode(payload.replacingOccurrences(of: "\"note\":null,", with: "")))
        XCTAssertThrowsError(try decode(payload.replacingOccurrences(
            of: "\"shares_visibility\":\"mutual_followers\",",
            with: ""
        )))
    }

    func testShareCardsUsePageSourcesAndViewerVoteAndMetrics() throws {
        func fixture(_ name: String) throws -> [String: Any] {
            try XCTUnwrap(JSONSerialization.jsonObject(with: ApiFixtureLoader.data(name)) as? [String: Any])
        }
        let detail = try fixture("native.comments.post-detail.capped-metrics")
        let list = try fixture("native.list-items.default")
        let postID = "70000000-0000-7000-8000-000000005400"
        func share(_ id: String, type: String, path: String) -> [String: Any] {
            [
                "id": "share-\(id)", "entity_type": type, "entity_id": id, "path": path,
                "title": "Fallback", "note": NSNull(), "shared_at": "2026-05-12T10:00:00Z"
            ]
        }
        let page: [String: Any] = try [
            "shares_visibility": "everyone", "page_info": ["has_next_page": false],
            "results": [
                share(postID, type: "post", path: "/review/\(postID)"),
                share("item-1", type: "rss_feed_item", path: "/news?rss_item=item-1")
            ],
            "posts": [postID: XCTUnwrap(detail["post"])],
            "rss_feed_items": XCTUnwrap(list["rss_feed_items"]),
            "posts_metrics": [postID: XCTUnwrap(detail["post_metrics"])],
            "election_votes": [postID: XCTUnwrap(detail["election_vote"])]
        ]
        let result = try APIClient.makeDecoder().decode(
            UserProfileShares.self, from: JSONSerialization.data(withJSONObject: page)
        )
        guard case let .post(post, metrics, _, vote) = result.results.first?.card,
              case let .article(item, _, _, _, _) = result.results.last?.card else {
            return XCTFail("Expected both hydrated sources")
        }
        XCTAssertEqual(post.title, "Comment thread fixture")
        XCTAssertEqual(metrics?.count.descendants, 1_000)
        XCTAssertEqual(metrics?.countCapped.descendants, true)
        XCTAssertEqual(vote, .like)
        XCTAssertEqual(item.id, "item-1")
    }

    func testUnavailableSharesRequireAnExplicitMarkerAndExcludeSourceDetails() throws {
        func decode(_ fields: String) throws -> UserProfileShare {
            let row = """
            {"id":"70000000-0000-7000-8000-000000005542","shared_at":"2026-05-12T10:00:00Z",\(fields)}
            """
            return try APIClient.makeDecoder().decode(UserProfileShare.self, from: Data(row.utf8))
        }
        let hidden = try decode(#""note":null,"unavailable":true"#)
        XCTAssertNil(hidden.source)
        XCTAssertNil(hidden.note)
        XCTAssertEqual(hidden.id, "70000000-0000-7000-8000-000000005542")
        XCTAssertThrowsError(try decode(#""unavailable":true"#))
        XCTAssertThrowsError(try decode(#""note":null"#))
        XCTAssertThrowsError(try decode(#""note":null,"unavailable":false"#))
        for field in ["entity_id", "entity_type", "post_type", "path", "title"] {
            XCTAssertThrowsError(try decode(#""note":"note","unavailable":true,"\#(field)":"hidden""#))
        }
    }
}
