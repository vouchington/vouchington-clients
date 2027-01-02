import Foundation
#if canImport(FoundationNetworking)
    import FoundationNetworking
#endif
@testable import VouchaAPI
import VouchaCore
@testable import VouchaModels
import VouchaTestSupport
import XCTest

extension MembershipAPITransportTests {
    func testPlayBridgeUsesBasePlanAndRejectsUnknownObservationStates() throws {
        let data = try nativeMembershipFixture("native.memberships.plans.default")
        let products = try makeVouchaDecoder().decode(MembershipPlansResponse.self, from: data).products
        let catalog = try XCTUnwrap(AndroidPlayCatalog(products))
        XCTAssertEqual(catalog.plans.count, 2)
        XCTAssertTrue(catalog.plans.allSatisfy { $0.application == "ai.voucha.android" && $0.environment == "test" })
        for (value, replacement) in [("monthly", ""), ("test", "production"), ("ai.voucha.android", "other.app")] {
            let changed = String(decoding: data, as: UTF8.self)
                .replacingOccurrences(of: "\"\(value)\"", with: "\"\(replacement)\"")
            let invalid = try makeVouchaDecoder().decode(MembershipPlansResponse.self, from: Data(changed.utf8))
            XCTAssertNil(AndroidPlayCatalog(invalid.products))
        }
        let plans = try JSONSerialization.jsonObject(with: Data(catalog.encodedPlans().utf8))
        let rows = try XCTUnwrap(plans as? [[String: String]])
        XCTAssertEqual(rows.first?["basePlan"], "monthly")
        let result = try AndroidPlayCatalog.observations(from: #"[{"token":"fixture","status":"PENDING"}]"#)
        XCTAssertEqual(result.first?.token, "fixture")
        XCTAssertEqual(result.first?.status, .pending)
        XCTAssertThrowsError(try AndroidPlayCatalog.observations(from: #"[{"token":"fixture","status":"UNKNOWN"}]"#))
    }

    func testPlayRestoreObservesAcceptedIDBeforeRefreshingMembership() async throws {
        let data = try nativeMembershipFixture("native.memberships.verification.pending.google")
        var body = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
        var item = try XCTUnwrap(body["verification"] as? [String: Any])
        item["status"] = "verified"
        item["reason_code"] = NSNull()
        body["verification"] = item
        let api = try client([
            identity(), Reply(status: 202, body: data),
            Reply(status: 200, body: JSONSerialization.data(withJSONObject: body)),
            Reply(status: 200, body: nativeMembershipFixture("native.memberships.me.default"))
        ])
        let transport = try await MembershipAPITransport(
            client: api, accountId: "user-1", expectedEpoch: api.sessionEpoch
        )
        let recovery = MembershipPurchaseSession(
            transport: transport, store: store, outbox: MembershipEvidenceOutbox(storage: storage),
            keys: MembershipQueueKeys(values: [key]), clock: MembershipManualClock(now: Date())
        )
        let result = try await recovery.submitPlayObservation(token: "fixture-play-purchase-token", pending: false)
        let verified = try await recovery.finishPlayObservation(result)
        XCTAssertEqual(verified.status, "verified")
        XCTAssertEqual(wire.captured.count, 4)
        XCTAssertEqual(wire.captured[2].url?.lastPathComponent, result.verification.id)
        XCTAssertEqual(wire.captured[3].url?.lastPathComponent, "me")
    }

    func testPlayRestoreReplaysTheSamePhaseAndRechecksSettlementWithoutAnIntent() async throws {
        let data = try nativeMembershipFixture("native.memberships.verification.pending.google")
        let accepted = Reply(status: 202, body: data)
        let api = try client([identity(), accepted, Reply(status: 200, body: data), accepted])
        let transport = try await MembershipAPITransport(
            client: api, accountId: "user-1", expectedEpoch: api.sessionEpoch
        )
        let recovery = MembershipPurchaseSession(
            transport: transport, store: store, outbox: MembershipEvidenceOutbox(storage: storage),
            keys: MembershipQueueKeys(values: [key, UUID().uuidString, nextKey]),
            clock: MembershipManualClock(now: Date())
        )
        for pending in [true, true, false] {
            _ = try await recovery.submitPlayObservation(token: "fixture-play-purchase-token", pending: pending)
        }
        let requests = wire.captured.filter { $0.httpMethod == "POST" }
        XCTAssertEqual(requests.map { $0.url?.path }, Array(repeating: "/api/v1/membership-verifications", count: 3))
        let bodies = try requests.map { request in
            try XCTUnwrap(JSONSerialization.jsonObject(with: XCTUnwrap(request.httpBody)) as? [String: Any])
        }
        XCTAssertEqual(bodies.compactMap { $0["idempotency_key"] as? String }, [key, key, nextKey])
        for body in bodies {
            XCTAssertNil(body["purchase_intent_id"])
            XCTAssertEqual(body["provider"] as? String, "google_play")
            XCTAssertEqual(body["evidence"] as? [String: String], ["purchase_token": "fixture-play-purchase-token"])
        }
        XCTAssertTrue(store.launches.isEmpty)
    }
}
