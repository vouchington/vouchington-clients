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
