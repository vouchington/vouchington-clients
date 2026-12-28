import Foundation
#if canImport(FoundationNetworking)
    import FoundationNetworking
#endif
@testable import VouchaAPI
import VouchaCore
@testable import VouchaModels
import XCTest

final class MembershipAPITransportTests: XCTestCase {
    private typealias Reply = SessionRecoveryTransport.Reply
    private let host = "membership-\(UUID().uuidString.lowercased()).test"
    private let wire = SessionRecoveryTransport()
    private let storage = MembershipEvidenceStorageDouble()
    private let store = MembershipRecordingStore()
    private let key = "00000000-0000-7000-8000-000000000803"
    private let verificationId = "00000000-0000-7000-8000-000000000807"

    override func tearDown() {
        SessionRecoveryProtocol.remove(host)
        super.tearDown()
    }

    private func client(_ responses: [Reply]) throws -> APIClient {
        wire.handler = { _, index in
            guard index <= responses.count else { return Reply(status: 500, body: Data()) }
            return responses[index - 1]
        }
        SessionRecoveryProtocol.register(wire, host: host)
        return try APIClient(
            config: AppConfig(baseURL: XCTUnwrap(URL(string: "https://\(host)"))),
            protocolClasses: [SessionRecoveryProtocol.self]
        )
    }

    private func session(_ client: APIClient, user: String = "user-1") async throws -> MembershipPurchaseSession {
        let transport = try await MembershipAPITransport(
            client: client, accountId: user, expectedEpoch: client.sessionEpoch
        )
        return MembershipPurchaseSession(
            transport: transport, store: store,
            outbox: MembershipEvidenceOutbox(storage: storage),
            keys: MembershipQueueKeys(values: [key]), clock: MembershipManualClock(now: Date())
        )
    }

    private func start(_ session: MembershipPurchaseSession) async throws -> MembershipPurchaseOutcome {
        let intent = try purchase("native.memberships.purchase-intent.apple.default").purchaseIntent
        let plans = try makeVouchaDecoder().decode(
            MembershipPlansResponse.self, from: nativeMembershipFixture("native.memberships.plans.default")
        )
        return try await session.purchase(
            productId: intent.productId, provider: intent.provider, surface: .appleIOS, products: plans.products,
            overview: decodeOverview("native.memberships.me.default")
        )
    }

    private func identity(_ id: String = "user-1") -> Reply {
        Reply(status: 200, body: Data(#"{"identity":{"id":"\#(id)"}}"#.utf8))
    }

    private func fixture(_ name: String, _ status: Int = 200) throws -> Reply {
        try Reply(status: status, body: nativeMembershipFixture("native.memberships.\(name).default"))
    }

    func testLostSubmissionRestartsOnlyForMatchingAccountAndReplaysOriginalRequest() async throws {
        let unavailable = Reply(status: 503, body: Data("{}".utf8))
        // The sample status GET describes a different verification. Advance the pending record instead.
        let verified = try fixture("verification-status.verified")
        let body = String(decoding: verified.body, as: UTF8.self)
            .replacingOccurrences(of: "00000000-0000-7000-8000-000000000808", with: verificationId)
        let api = try client([
            identity(), fixture("purchase-intent.apple", 201), unavailable, unavailable,
            identity("user-2"), identity(), fixture("verification.pending"),
            Reply(status: 200, body: Data(body.utf8)), fixture("me")
        ])
        let original = try await session(api)
        do {
            _ = try await start(original)
            XCTFail("No verification acceptance was received")
        } catch {
            XCTAssertEqual(wire.captured.count, 4)
        }
        api.fenceSessionRequests()
        let other = try await session(api, user: "user-2")
        let unrelated = try await other.recoverPendingEvidence()
        XCTAssertTrue(unrelated.isEmpty)
        api.fenceSessionRequests()
        let resumed = try await session(api)
        let results = try await resumed.recoverPendingEvidence()
        let result = try XCTUnwrap(results.first)
        XCTAssertFalse(result.sheetRequested)
        XCTAssertTrue(result.replayed)
        XCTAssertEqual(result.verificationStatus, "verified")
        XCTAssertEqual(result.idempotencyKey, key)
        XCTAssertEqual(store.launches.count, 1)
        let cleared = try await resumed.recoverPendingEvidence()
        XCTAssertTrue(cleared.isEmpty)
        let requests = wire.captured
        XCTAssertEqual(requests.compactMap(\.url?.lastPathComponent), [
            "identity", "membership-purchase-intents", "membership-verifications", "membership-verifications",
            "identity", "identity", "membership-verifications", verificationId, "me"
        ])
        for request in requests where request.url?.lastPathComponent == "membership-verifications" {
            XCTAssertEqual(request.httpMethod, "POST")
            let object = try JSONSerialization.jsonObject(with: XCTUnwrap(request.httpBody)) as? NSDictionary
            XCTAssertEqual(object, [
                "idempotency_key": key, "provider": "apple_app_store", "purchase_intent_id": key,
                "evidence": ["signed_transaction": "fixture-signed-transaction"]
            ] as NSDictionary)
        }
    }

    func testConflictAndChangedSessionPreventPurchase() async throws {
        let api = try client([identity(), fixture("purchase-intent.conflict", 409)])
        let active = try await session(api)
        let result = try await start(active)
        XCTAssertEqual(result.refusal, .conflict)
        api.fenceSessionRequests()
        do {
            _ = try await start(active)
            XCTFail("Session was replaced")
        } catch is CancellationError {}
        XCTAssertTrue(store.launches.isEmpty)
        XCTAssertEqual(wire.captured.count, 2)
    }

    func testFailedSecureWritePreventsSubmission() async throws {
        storage.refuseWrites()
        let api = try client([identity(), fixture("purchase-intent.apple", 201)])
        do {
            _ = try await start(session(api))
            XCTFail("Storage unavailable")
        } catch let error as CocoaError {
            XCTAssertEqual(error.code, .fileWriteUnknown)
        }
        XCTAssertEqual(store.launches.count, 1)
        XCTAssertEqual(wire.captured.count, 2)
    }

    func testMismatchedAccountCannotConstructTransport() async throws {
        let api = try client([identity("someone-else")])
        do {
            _ = try await session(api)
            XCTFail("Account was replaced")
        } catch is CancellationError {}
        XCTAssertEqual(wire.captured.count, 1)
    }

    func testNewAcceptanceRemovesEvidenceBeforePollingAndRequiresTheAcceptedVerificationID() async throws {
        let api = try client([
            identity(), fixture("purchase-intent.apple", 201), fixture("verification.pending", 202),
            fixture("verification-status.verified")
        ])
        let active = try await session(api)
        do {
            _ = try await start(active)
            XCTFail("The unmodified status fixture belongs to another verification")
        } catch MembershipPurchaseError.unexpectedResponse {}
        let pending = try await active.recoverPendingEvidence()
        XCTAssertTrue(pending.isEmpty)
        XCTAssertEqual(wire.captured.count, 4)
        XCTAssertEqual(wire.captured.last?.url?.lastPathComponent, verificationId)
    }

    func testDuplicateStoreObservationsReuseOnlyMatchingEvidence() throws {
        let outbox = MembershipEvidenceOutbox(storage: storage)
        func body(_ key: String, _ json: String) throws -> NativeMembershipVerificationSubmission {
            try NativeMembershipVerificationSubmission(
                evidence: DecodedJSONValue(exactJSONData: Data(json.utf8)), idempotencyKey: key,
                provider: "apple_app_store", purchaseIntentId: key
            )
        }
        let first = try body("one", #"{"a":"first","b":"second"}"#)
        let observed = try body("two", #"{"b":"second","a":"first"}"#)
        let changed = try body("three", #"{"b":"another"}"#)
        _ = try outbox.save(first, transaction: "original", scope: "user")
        let duplicate = try outbox.save(observed, transaction: "original", scope: "user")
        XCTAssertEqual(duplicate.idempotencyKey, "one")
        XCTAssertThrowsError(try outbox.save(changed, transaction: "original", scope: "user"))
        XCTAssertThrowsError(try outbox.save(first, transaction: "new", scope: "user"))
        try outbox.remove(first, scope: "user")
        XCTAssertTrue(try outbox.pending(scope: "user").isEmpty)
    }

    func testRelaunchFindsAcceptedPendingVerificationWithoutAnOutboxRecord() async throws {
        let overview = Data("""
        {"membership":null,"pending":{"grants":0,"switches":[],"financial_operations":[],"verifications":[
          {"id":"00000000-0000-7000-8000-000000000808","status":"pending","reason_code":null,"provider":"apple_app_store"}
        ]}}
        """.utf8)
        let api = try client([
            identity(), Reply(status: 200, body: overview), fixture("verification-status.verified"), fixture("me")
        ])
        let active = try await session(api)
        try await active.resumePendingVerifications()
        XCTAssertEqual(wire.captured.compactMap(\.url?.lastPathComponent), [
            "identity", "me", "00000000-0000-7000-8000-000000000808", "me"
        ])
        XCTAssertTrue(store.launches.isEmpty)
    }

    func testVerificationRefusalIsNotRetriedAndLeavesTheOriginalEvidence() async throws {
        let api = try client([
            identity(), fixture("purchase-intent.apple", 201), Reply(status: 403, body: Data("{}".utf8))
        ])
        let active = try await session(api)
        do {
            _ = try await start(active)
            XCTFail("Server refused evidence")
        } catch VouchaError.forbidden {}
        XCTAssertEqual(wire.captured.count, 3)
        let pending = try MembershipEvidenceOutbox(storage: storage).pending(scope: active.transport.evidenceScope)
        XCTAssertEqual(pending.map(\.idempotencyKey), [key])
    }

    func testStoreServiceAndGrantRoutes() {
        assertEndpoint(
            .microsoftStoreServiceTickets,
            method: .POST,
            path: "/api/v1/memberships/microsoft-store/service-tickets",
            body: [:]
        )
        let id = "00000000-0000-7000-8000-000000000802"
        assertEndpoint(
            .revokeMembershipGrant(grantId: id, reason: "Incorrect grant"),
            method: .DELETE,
            path: "/api/v1/membership-grants/\(id)",
            body: ["reason": "Incorrect grant"]
        )
    }
}
