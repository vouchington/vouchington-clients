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
            "path":"/review/70000000-0000-7000-8000-000000005541"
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
        XCTAssertEqual(share.entityType, .post)
        XCTAssertNotEqual(share.id, share.entityId)
        XCTAssertThrowsError(try decode(payload.replacingOccurrences(of: "\"note\":null,", with: "")))
        XCTAssertThrowsError(try decode(payload.replacingOccurrences(
            of: "\"shares_visibility\":\"mutual_followers\",",
            with: ""
        )))
    }
}
