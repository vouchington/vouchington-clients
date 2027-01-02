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
