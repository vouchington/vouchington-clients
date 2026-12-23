import Foundation
import ViewInspector
@testable import VouchaAPI
@testable import VouchaFeatures
import VouchaTestSupport
import XCTest

/// The history names the account that made a change. The server sends no person once that
/// account is deleted, and the web calls that, like an account without a username, deleted.
@MainActor
final class DynamicConfigHistoryActorTests: XCTestCase {
    func testCurrentAccountIsNamedByUsername() throws {
        let sut = try section(changedBy: ["id": "account-1", "username": "qa-developer"])

        XCTAssertNoThrow(try sut.inspect().find(text: "qa-developer"))
        XCTAssertThrowsError(try sut.inspect().find(text: "Deleted user"))
    }

    func testDeletedAccountReadsDeletedUser() throws {
        let sut = try section(changedBy: NSNull())

        XCTAssertNoThrow(try sut.inspect().find(text: "Deleted user"))
    }

    func testAccountWithoutUsernameNeverShowsItsId() throws {
        let sut = try section(changedBy: ["id": "account-1", "username": NSNull()])

        XCTAssertNoThrow(try sut.inspect().find(text: "Deleted user"))
        XCTAssertThrowsError(try sut.inspect().find(ViewType.Text.self) {
            try $0.string().contains("account-1")
        })
    }

    private func section(changedBy: Any) throws -> NativeDynamicConfigHistorySection {
        var root = try XCTUnwrap(JSONSerialization.jsonObject(
            with: ApiFixtureLoader.data("native.dynamic-config.history.default")
        ) as? [String: Any])
        var entry = try XCTUnwrap((root["history"] as? [[String: Any]])?.first)
        entry["changed_by"] = changedBy
        root["history"] = [entry]
        let response = try JSONDecoder.vouchaFixtureDecoder.decode(
            DynamicConfigHistoryResponse.self,
            from: JSONSerialization.data(withJSONObject: root)
        )
        return NativeDynamicConfigHistorySection(history: response.history)
    }
}
