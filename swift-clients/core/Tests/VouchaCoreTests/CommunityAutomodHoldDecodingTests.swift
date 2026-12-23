import Foundation
import VouchaModels
import XCTest

final class CommunityAutomodHoldDecodingTests: XCTestCase {
    func testHeldEntryDecodesItsRule() throws {
        let entry = try entry { _ in }

        XCTAssertEqual(entry.automodHold?.ruleId, "00000000-0000-7000-8000-000000000903")
        XCTAssertEqual(entry.automodHold?.ruleText, "No referral links")
    }

    func testNullHoldAndNullRuleFieldsDecode() throws {
        XCTAssertNil(try entry { $0["automod_hold"] = NSNull() }.automodHold)

        let bare = try entry { $0["automod_hold"] = ["rule_id": NSNull(), "rule_text": NSNull()] }

        XCTAssertNotNil(bare.automodHold)
        XCTAssertNil(bare.automodHold?.ruleId)
        XCTAssertNil(bare.automodHold?.ruleText)
    }

    func testMissingHoldKeysAreDecodingErrors() {
        XCTAssertThrowsError(try entry { $0["automod_hold"] = nil })
        XCTAssertThrowsError(try entry { $0["automod_hold"] = ["rule_id": NSNull()] })
        XCTAssertThrowsError(try entry { $0["automod_hold"] = ["rule_text": NSNull()] })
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
