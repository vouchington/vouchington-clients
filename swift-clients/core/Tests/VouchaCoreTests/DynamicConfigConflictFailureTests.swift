import Foundation
@testable import VouchaAPI
import VouchaTestSupport
import XCTest

final class DynamicConfigConflictFailureTests: XCTestCase {
    func testKeepsEveryScalarSettingInTheOrderSent() throws {
        let failure = try failure(
            current: #"{"zeta":1,"mode":"off","nothing":null,"list":[1],"object":{},"alpha":false}"#
        )

        XCTAssertEqual(failure.current, [
            .init(name: "zeta", value: .number(1)),
            .init(name: "mode", value: .string("off")),
            .init(name: "alpha", value: .boolean(false))
        ])
        XCTAssertEqual(failure.value(of: "mode"), .string("off"))
        XCTAssertEqual(failure.related(to: "mode").map(\.name), ["zeta", "alpha"])
    }

    func testSavedFieldThatIsMissingOrNotAScalarHasNoValue() throws {
        XCTAssertNil(try failure(current: #"{"other":1}"#).value(of: "mode"))
        XCTAssertNil(try failure(current: #"{"mode":null,"other":1}"#).value(of: "mode"))
    }

    func testRelatedSettingsFixtureKeepsAllEighteen() throws {
        let data = ApiFixtureLoader.data("native.dynamic-config.update.conflict-related-settings")

        XCTAssertThrowsError(try DynamicConfigConflictFailure.check(
            statusCode: 409, code: "DYNAMIC_CONFIG_CONFLICT", data: data
        )) { error in
            let failure = error as? DynamicConfigConflictFailure
            XCTAssertEqual(failure?.current.count, 18)
            XCTAssertEqual(failure?.current.first?.name, "multiplier_2_plus_oauth")
            XCTAssertEqual(failure?.current.last?.name, "weight_new_account")
            XCTAssertEqual(failure?.value(of: "threshold_30_days_ms"), .number(3_456_000_000))
            XCTAssertEqual(failure?.related(to: "threshold_30_days_ms").count, 17)
        }
    }

    private func failure(current: String) throws -> DynamicConfigConflictFailure {
        do {
            try DynamicConfigConflictFailure.check(
                statusCode: 409,
                code: "DYNAMIC_CONFIG_CONFLICT",
                data: Data(#"{"code":"DYNAMIC_CONFIG_CONFLICT","current":\#(current)}"#.utf8)
            )
        } catch let failure as DynamicConfigConflictFailure {
            return failure
        }
        return try XCTUnwrap(nil as DynamicConfigConflictFailure?, "the body was not read as a conflict")
    }
}
