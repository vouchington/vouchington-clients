import Foundation
import VouchaAPI
import VouchaModels
import XCTest

final class WarningContractTests: XCTestCase {
    func testAdminWarningNamesExactlyTheReportOrThePerson() throws {
        let report = try Endpoint.issueAdminWarning(
            target: .report("report-1"), reason: "Spam", resolveReport: true
        )
        let person = try Endpoint.issueAdminWarning(target: .user("user-2"), reason: "Spam")

        XCTAssertEqual(try json(report), #"{"reason":"Spam","reportId":"report-1","resolveReport":true}"#)
        XCTAssertEqual(try json(person), #"{"reason":"Spam","userId":"user-2"}"#)
    }

    func testCommunityWarningNamesExactlyTheReportOrThePerson() throws {
        let report = Endpoint.createCommunityWarning(
            idOrSlug: "builders", target: .report("report-1"), reason: "Spam", resolveReport: true
        )
        let person = Endpoint.createCommunityWarning(idOrSlug: "builders", target: .user("user-2"), reason: "Spam")

        XCTAssertEqual(try json(report), #"{"reason":"Spam","reportId":"report-1","resolveReport":true}"#)
        XCTAssertEqual(try json(person), #"{"reason":"Spam","userId":"user-2"}"#)
    }

    func testFormTargetNeedsExactlyOneField() {
        XCTAssertEqual(WarningTarget(userId: " user-2 ", reportId: "  "), .user("user-2"))
        XCTAssertEqual(WarningTarget(userId: "", reportId: " report-1\n"), .report("report-1"))
        XCTAssertNil(WarningTarget(userId: "user-2", reportId: "report-1"))
        XCTAssertNil(WarningTarget(userId: " ", reportId: ""))
    }

    func testBothRepliesAcceptNullIds() throws {
        let data = try reply(Self.warning)
        let admin = try makeVouchaDecoder().decode(AdminUserWarningResponse.self, from: data).warning
        let community = try makeVouchaDecoder().decode(CommunityWarningResponse.self, from: data).warning

        XCTAssertEqual(admin.id, "warning-1")
        XCTAssertNil(admin.userId)
        XCTAssertNil(admin.caseId)
        XCTAssertNil(admin.reportId)
        XCTAssertEqual(community.id, "warning-1")
        XCTAssertNil(community.userId)
        XCTAssertNil(community.caseId)
        XCTAssertNil(community.communityId)
    }

    func testBothRepliesRejectAMissingFieldOrANullThatIsNotAllowed() throws {
        var invalid = Self.warning.keys.map { key in
            var warning = Self.warning
            warning[key] = nil
            return warning
        }
        invalid += ["id", "reason", "created_at"].map { key in
            var warning = Self.warning
            warning[key] = NSNull()
            return warning
        }

        for warning in invalid {
            let data = try reply(warning)
            XCTAssertThrowsError(try makeVouchaDecoder().decode(AdminUserWarningResponse.self, from: data))
            XCTAssertThrowsError(try makeVouchaDecoder().decode(CommunityWarningResponse.self, from: data))
        }
    }

    private static var warning: [String: Any] {
        [
            "id": "warning-1", "reason": "Spam", "created_at": "2026-06-01T12:30:00.000Z",
            "user_id": NSNull(), "case_id": NSNull(), "report_id": NSNull(), "community_id": NSNull(),
            "issued_by_id": NSNull(), "public_message": NSNull(), "revoked_at": NSNull(),
            "revoked_by_id": NSNull()
        ]
    }

    private func reply(_ warning: [String: Any]) throws -> Data {
        try JSONSerialization.data(withJSONObject: ["warning": warning])
    }

    private func json(_ endpoint: Endpoint) throws -> String {
        let encoder = JSONEncoder()
        encoder.outputFormatting = .sortedKeys
        let body = try XCTUnwrap(endpoint.body)
        return try XCTUnwrap(String(data: encoder.encode(body), encoding: .utf8))
    }
}
