import Foundation
import ViewInspector
@testable import VouchaAPI
@testable import VouchaFeatures
import VouchaLocalization
import VouchaModels
import XCTest

@MainActor
final class MembershipRefundReviewTests: NativeRouteSurfaceViewModelTestCase {
    private let path = "/api/v1/memberships/refundable-charges"
    private let userID = "019fafb8-a44c-73e2-890a-497ff3dd27a8"
    private let operationID = "019fafb8-a44c-73e2-890a-497ff3dd27a9"
    private var resolution: String {
        "/api/v1/memberships/refund-operations/\(operationID)/resolution"
    }

    func testUnavailableChargesKeepStoppedOperationAndWarningUntilRefresh() async throws {
        let model = try MembershipRefundReview(client: makeClient(), userID: userID)
        CannedFeedURLProtocol.handlers[path] = (
            ApiFixtureLoader.data("web.memberships.refundable-charges.unavailable"), 200
        )
        await model.load()
        let section = MembershipRefundSection(model: model)
        let operation = try XCTUnwrap(model.operations.first)
        XCTAssertEqual(operation.amount.knownCurrencyMajorUnitDecimal, 12)
        XCTAssertEqual(operation.requestedAt, ISO8601DateFormatter().date(from: "2026-07-01T12:00:00Z"))
        XCTAssertNoThrow(try section.inspect().find(text: operationID))
        for key: UiMessageKey in [
            .sharedMembershipRefundStopped, .sharedMembershipRefundDrop,
            .extractedAdminMembershipRefundPanelChargesUnavailable
        ] {
            XCTAssertNoThrow(try section.inspect().find(text: UiMessages.string(key, locale: Locale(identifier: "en"))))
        }
        XCTAssertTrue(try section.inspect().find(button: "Close refund").isDisabled())
        XCTAssertNoThrow(try section.inspect().find(button: "Retry"))
        let read = try XCTUnwrap(CannedFeedURLProtocol.capturedRequests.first { $0.url.path == path })
        XCTAssertEqual(read.url.query, "user_id=\(userID)")
        let revision = model.revision
        CannedFeedURLProtocol.handlers[path] = (
            ApiFixtureLoader.data("web.memberships.refundable-charges.default"), 200
        )
        await model.load()
        XCTAssertNil(model.message)
        await model.close(operation, reason: .outside, revision: revision)
        XCTAssertFalse(CannedFeedURLProtocol.capturedRequests.contains { $0.method == "POST" })
    }

    func testFailedReloadAfterClosingKeepsOtherOperationAndRetryOnlyReads() async throws {
        let model = try MembershipRefundReview(client: makeClient(), userID: userID)
        let other = "019fafb8-a44c-73e2-890a-497ff3dd27b9"
        let fixture = ApiFixtureLoader.data("web.memberships.refundable-charges.unavailable")
        var panel = try XCTUnwrap(JSONSerialization.jsonObject(with: fixture) as? [String: Any])
        let rows = try XCTUnwrap(panel["operations"] as? [[String: Any]])
        var second = try XCTUnwrap(rows.first)
        second["id"] = other
        panel["operations"] = rows + [second]
        CannedFeedURLProtocol.handlers[path] = try (JSONSerialization.data(withJSONObject: panel), 200)
        CannedFeedURLProtocol.handlers[resolution] = (Data(), 204)
        await model.load()
        let first = try XCTUnwrap(model.operations.first)
        CannedFeedURLProtocol.handlers[path] = (Data("{}".utf8), 503)
        await model.close(first, reason: .outside, revision: model.revision)
        XCTAssertEqual(model.operations.map(\.id), [other])
        let section = MembershipRefundSection(model: model)
        XCTAssertNoThrow(try section.inspect().find(button: "Retry"))
        XCTAssertNoThrow(try section.inspect().find(button: "Close refund"))
        XCTAssertNoThrow(try section.inspect().find(text: other))
        XCTAssertThrowsError(try section.inspect().find(text: operationID))
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 2)
        panel["operations"] = [second]
        panel["charges_error_code"] = nil
        CannedFeedURLProtocol.handlers[path] = try (JSONSerialization.data(withJSONObject: panel), 200)
        await model.load()
        XCTAssertNil(model.message)
        XCTAssertEqual(model.operations.map(\.id), [other])
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 3)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(resolution), 1)
    }

    func testConfirmationAppliesOnceToOriginalOperationOnly() async throws {
        let model = try MembershipRefundReview(client: makeClient(), userID: userID)
        CannedFeedURLProtocol.handlers[path] = (
            ApiFixtureLoader.data("web.memberships.refundable-charges.default"), 200
        )
        CannedFeedURLProtocol.handlers[resolution] = (Data(), 204)
        await model.load()
        let operation = try XCTUnwrap(model.operations.first)
        let revision = model.revision
        await model.close(operation, reason: .dispute, revision: revision)
        await model.close(operation, reason: .dispute, revision: revision)
        XCTAssertTrue(model.operations.isEmpty)
        XCTAssertEqual(model.message, .sharedMembershipRefundClosed)
        let posts = CannedFeedURLProtocol.capturedRequests.filter { $0.method == "POST" }
        XCTAssertEqual(posts.count, 1)
        XCTAssertEqual(posts.first?.url.path, resolution)
        let data = try Data(XCTUnwrap(posts.first?.body).utf8)
        XCTAssertEqual(try JSONDecoder().decode([String: String].self, from: data), ["reason": "lost_dispute"])
    }

    func testSwitchingMembersDoesNotReopenAConfirmedRefund() async throws {
        let client = try makeClient()
        let grant = MembershipGrantViewModel(client: client)
        let member = try JSONDecoder().decode(MembershipGrantUser.self, from: Data("{\"id\":\"\(userID)\"}".utf8))
        grant.selectedUser = member
        let original = try XCTUnwrap(grant.refunds)
        CannedFeedURLProtocol.handlers[path] = (
            ApiFixtureLoader.data("web.memberships.refundable-charges.default"),
            200
        )
        CannedFeedURLProtocol.handlers[resolution] = (Data(), 204)
        await original.load()
        let operation = try XCTUnwrap(original.operations.first)
        await original.close(operation, reason: .dispute, revision: original.revision)
        grant.selectedUser = try JSONDecoder().decode(MembershipGrantUser.self, from: Data(#"{"id":"other"}"#.utf8))
        await grant.refunds?.load()
        XCTAssertEqual(grant.refunds?.operations, [operation])
        grant.selectedUser = member
        await grant.refunds?.load()
        XCTAssertEqual(grant.refunds?.operations, [])
        client.fenceSessionRequests()
        grant.selectedUser = member
        await grant.refunds?.load()
        XCTAssertEqual(grant.refunds?.operations, [operation])
    }

    func testAnUnexpectedSuccessStatusDoesNotConfirmOrSuppressTheRefundOnReload() async throws {
        let model = try MembershipRefundReview(client: makeClient(), userID: userID)
        CannedFeedURLProtocol.handlers[path] = (
            ApiFixtureLoader.data("web.memberships.refundable-charges.default"), 200
        )
        CannedFeedURLProtocol.handlers[resolution] = (Data("{}".utf8), 200)
        await model.load()
        let operation = try XCTUnwrap(model.operations.first)
        await model.close(operation, reason: .outside, revision: model.revision)
        XCTAssertEqual(model.message, .sharedMembershipRefundCloseFailed)
        XCTAssertTrue(model.operations.isEmpty)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 1)
        await model.load()
        XCTAssertEqual(model.operations, [operation])
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(resolution), 1)
    }

    func testMissingRefundExplanationsRestoreTheLocalizedFallback() async throws {
        let model = try MembershipRefundReview(client: makeClient(), userID: userID)
        CannedFeedURLProtocol.handlers[path] = (
            ApiFixtureLoader.data("web.memberships.refundable-charges.default"), 200
        )
        for explanation in ["Check the invoice.", nil, "   "] {
            await model.load()
            XCTAssertNil(model.refusal)
            let operation = try XCTUnwrap(model.operations.first)
            var payload = ["code": "OTHER"]
            payload["message"] = explanation
            CannedFeedURLProtocol.handlers[resolution] = try (JSONEncoder().encode(payload), 409)
            await model.close(operation, reason: .other, revision: model.revision)
            let expected = explanation == "Check the invoice."
                ? "Check the invoice." : uiEnglish(.sharedMembershipRefundCloseFailed)
            XCTAssertNoThrow(try MembershipRefundSection(model: model).inspect().find(text: expected))
        }
    }

    func testRefusalRequiresReloadAndSelectionChangeInvalidatesOldOperation() async throws {
        let grant = try MembershipGrantViewModel(client: makeClient())
        grant.selectedUser = try JSONDecoder().decode(
            MembershipGrantUser.self, from: Data("{\"id\":\"\(userID)\"}".utf8)
        )
        let model = try XCTUnwrap(grant.refunds)
        CannedFeedURLProtocol.handlers[path] = (
            ApiFixtureLoader.data("web.memberships.refundable-charges.default"), 200
        )
        let cases: [(String, UiMessageKey)] = [
            ("BUSY", .sharedMembershipRefundBusy), ("STOPPED", .sharedMembershipRefundStopped),
            ("CLOSED", .sharedMembershipRefundClosed), ("COMPLETE", .sharedMembershipRefundGone),
            ("NOT_FOUND", .sharedMembershipRefundGone), ("UNKNOWN", .sharedMembershipRefundCloseFailed)
        ]
        for (code, message) in cases {
            await model.load()
            let operation = try XCTUnwrap(model.operations.first)
            CannedFeedURLProtocol.handlers[resolution] = (
                Data("{\"code\":\"MEMBERSHIP_REFUND_\(code)\",\"message\":\"raw\"}".utf8),
                code == "NOT_FOUND" ? 404 : 409
            )
            await model.close(operation, reason: .other, revision: model.revision)
            XCTAssertEqual(model.message, message)
            let section = try MembershipRefundSection(model: model).inspect()
            if code == "UNKNOWN" {
                XCTAssertNoThrow(try section.find(text: "raw"))
            } else {
                XCTAssertThrowsError(try section.find(text: "raw"))
            }
            XCTAssertTrue(model.operations.isEmpty)
        }
        await model.load()
        let operation = try XCTUnwrap(model.operations.first)
        let revision = model.revision
        grant.resetRefundReview()
        XCTAssertEqual(grant.selectedUser?.id, userID)
        XCTAssertFalse(model.current)
        grant.selectedUser = nil
        await model.close(operation, reason: .other, revision: revision)
        XCTAssertTrue(model.operations.isEmpty)
        XCTAssertEqual(CannedFeedURLProtocol.capturedRequests.filter { $0.method == "POST" }.count, cases.count)
    }
}
