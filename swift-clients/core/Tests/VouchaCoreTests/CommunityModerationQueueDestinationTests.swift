import Foundation
import VouchaModels
import XCTest

final class CommunityModerationQueueDestinationTests: XCTestCase {
    func testTheDestinationComesFromTheEntry() throws {
        let entry = try entry { _ in }

        XCTAssertEqual(entry.linkDestination?.text, "https://example.com/held-link")
        XCTAssertEqual(entry.linkDestination?.url?.absoluteString, "https://example.com/held-link")
        XCTAssertNotNil(entry.reviewVersion)
    }

    func testAnAddressTheAppDoesNotOpenIsStillShown() throws {
        let destination = try entry { $0["link_url"] = "http://example.com/story" }.linkDestination

        XCTAssertEqual(destination?.text, "http://example.com/story")
        XCTAssertNil(destination?.url)
    }

    func testNullOrBlankHasNoDestination() throws {
        XCTAssertNil(try entry { $0["link_url"] = NSNull() }.linkDestination)
        XCTAssertNil(try entry { $0["link_url"] = "  " }.linkDestination)
        XCTAssertNil(try entry { $0["review_version"] = NSNull() }.reviewVersion)
    }

    func testMissingKeysAreDecodingErrors() {
        XCTAssertThrowsError(try entry { $0["author_sees_rejection_reason"] = nil })
        XCTAssertThrowsError(try entry { $0["link_url"] = nil })
        XCTAssertThrowsError(try entry { $0["review_version"] = nil })
    }

    private func entry(_ change: (inout [String: Any]) -> Void) throws -> CommunityModerationQueueEntry {
        var page = try XCTUnwrap(JSONSerialization.jsonObject(
            with: ApiFixtureLoader.data("native.communities.moderation-queue.held.default")
        ) as? [String: Any])
        var entry = try XCTUnwrap((page["entries"] as? [[String: Any]])?.first)
        change(&entry)
        page["entries"] = [entry]
        let response = try makeVouchaDecoder().decode(
            CommunityModerationQueueResponse.self,
            from: JSONSerialization.data(withJSONObject: page)
        )
        return try XCTUnwrap(response.entries.first)
    }
}
