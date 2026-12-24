import Foundation
import VouchaAPI
import VouchaModels
import XCTest

/// The server sends no appellant for an appeal about an anonymous post.
final class ModerationAppealNullAppellantTests: XCTestCase {
    func testSummaryAndReconciliationKeepANullAppellant() throws {
        let response = try decodeList(listObject())
        let summary = try XCTUnwrap(response.appeals.first)
        XCTAssertNil(summary.appellantUserId)
        XCTAssertNil(summary.appellant)

        let detail = try decodeEnvelope(detailObject()).appeal
        XCTAssertNil(detail.appellantUserId)
        XCTAssertNil(try XCTUnwrap(detail.staffContext).appellant)
        let updated = summary.updating(from: detail)
        XCTAssertNil(updated.appellantUserId)
        XCTAssertNil(updated.appellant)
    }

    func testSummaryRejectsAnOmittedAppellantField() throws {
        for key in ["appellant_user_id", "appellant"] {
            var object = try listObject()
            var row = try XCTUnwrap((object["appeals"] as? [[String: Any]])?.first)
            row.removeValue(forKey: key)
            object["appeals"] = [row]
            XCTAssertThrowsError(try decodeList(object), key)
        }
    }

    func testDetailRejectsAnOmittedAppellantField() throws {
        var withoutId = try detailObject()
        var appeal = try XCTUnwrap(withoutId["appeal"] as? [String: Any])
        appeal.removeValue(forKey: "appellant_user_id")
        withoutId["appeal"] = appeal
        XCTAssertThrowsError(try decodeEnvelope(withoutId))

        var withoutActor = try detailObject()
        appeal = try XCTUnwrap(withoutActor["appeal"] as? [String: Any])
        var staff = try XCTUnwrap(appeal["staff_context"] as? [String: Any])
        staff.removeValue(forKey: "appellant")
        appeal["staff_context"] = staff
        withoutActor["appeal"] = appeal
        XCTAssertThrowsError(try decodeEnvelope(withoutActor))
    }

    func testReencodedDetailStillCarriesTheNullAppellant() throws {
        let encoder = JSONEncoder()
        encoder.keyEncodingStrategy = .convertToSnakeCase
        encoder.dateEncodingStrategy = .iso8601
        let data = try encoder.encode(decodeEnvelope(detailObject()))

        XCTAssertNil(try makeVouchaDecoder().decode(ModerationAppealEnvelope.self, from: data).appeal.appellantUserId)
    }

    private func listObject() throws -> [String: Any] {
        var object = try fixture("native.moderation.appeals.default")
        var row = try XCTUnwrap((object["appeals"] as? [[String: Any]])?.first)
        row["appellant_user_id"] = NSNull()
        row["appellant"] = NSNull()
        object["appeals"] = [row]
        return object
    }

    private func detailObject() throws -> [String: Any] {
        var object = try fixture("native.moderation.appeals.detail.default")
        var appeal = try XCTUnwrap(object["appeal"] as? [String: Any])
        var staff = try XCTUnwrap(appeal["staff_context"] as? [String: Any])
        staff["appellant"] = NSNull()
        appeal["staff_context"] = staff
        appeal["appellant_user_id"] = NSNull()
        object["appeal"] = appeal
        return object
    }

    private func fixture(_ id: String) throws -> [String: Any] {
        try XCTUnwrap(JSONSerialization.jsonObject(with: ApiFixtureLoader.data(id)) as? [String: Any])
    }

    private func decodeList(_ object: [String: Any]) throws -> ModerationAppealListResponse {
        try makeVouchaDecoder().decode(
            ModerationAppealListResponse.self,
            from: JSONSerialization.data(withJSONObject: object)
        )
    }

    private func decodeEnvelope(_ object: [String: Any]) throws -> ModerationAppealEnvelope {
        try makeVouchaDecoder().decode(
            ModerationAppealEnvelope.self,
            from: JSONSerialization.data(withJSONObject: object)
        )
    }
}
