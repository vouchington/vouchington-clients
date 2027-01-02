import Foundation
#if canImport(FoundationNetworking)
    import FoundationNetworking
#endif
@testable import VouchaAPI
import VouchaCore
@testable import VouchaModels
import VouchaTestSupport
import XCTest

final class MembershipAPITransportTests: XCTestCase {
    private typealias Reply = SessionRecoveryTransport.Reply
    private let host = "membership-\(UUID().uuidString.lowercased()).test"
    private let wire = SessionRecoveryTransport()
    private let storage = MembershipEvidenceStorageDouble()
    private let store = MembershipRecordingStore()
    private let key = "00000000-0000-7000-8000-000000000803"
    private let nextKey = "00000000-0000-7000-8000-000000000804"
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
            keys: MembershipQueueKeys(values: [key, nextKey]), clock: MembershipManualClock(now: Date())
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

    func testRestoreCancellationSkipsFinalRead() async throws {
        let restore = try await session(client([identity()]))
        do {
            _ = try await restore.finishAppleRestore([.failure(CancellationError())])
            XCTFail("Restore ignored cancellation")
        } catch is CancellationError {}
        XCTAssertEqual(wire.captured.count, 1)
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

    func testAppleObservationsSendOnlyTheOriginalPurchasersIntent() async throws {
        let accepted = try fixture("verification.pending", 202)
        let api = try client([identity(), accepted, accepted])
        let purchaseSession = try await session(api)
        let token = UUID()
        _ = try await purchaseSession.submitAppleObservation(
            transactionID: 51, signedTransaction: "fixture.direct.signature",
            ownership: .purchased(appAccountToken: token)
        )
        _ = try await purchaseSession.submitAppleObservation(
            transactionID: 52, signedTransaction: "fixture.shared.signature", ownership: .familyShared
        )
        let requests = wire.captured.filter { $0.httpMethod == "POST" }
        XCTAssertEqual(requests.map { $0.url?.path }, Array(repeating: "/api/v1/membership-verifications", count: 2))
        let bodies = try requests.map { request in
            try XCTUnwrap(JSONSerialization.jsonObject(with: XCTUnwrap(request.httpBody)) as? [String: Any])
        }
        XCTAssertEqual(bodies.first?["purchase_intent_id"] as? String, token.uuidString.lowercased())
        XCTAssertNil(bodies.last?["purchase_intent_id"])
        XCTAssertEqual(
            bodies.last?["evidence"] as? [String: String],
            ["signed_transaction_info": "fixture.shared.signature"]
        )
        XCTAssertTrue(store.launches.isEmpty)
    }

    func testSubmissionPreservesPublishedEvidenceKeysForEachStore() async throws {
        let path = "api-fixtures/v1/manifest.json"
        let root = try ContractRoot.url(requiredPaths: [path])
        let data = try Data(contentsOf: ContractRoot.requiredURL(path, root: root))
        let manifest = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
        let fixtures = try XCTUnwrap(manifest["fixtures"] as? [[String: Any]])
        let names = ["default", "google", "microsoft"].map { "native.memberships.verification.pending.\($0)" }
        let accepted = try names.map { try Reply(status: 202, body: nativeMembershipFixture($0)) }
        let api = try client([identity()] + accepted)
        let transport = try await MembershipAPITransport(
            client: api, accountId: "user-1", expectedEpoch: api.sessionEpoch
        )
        for name in names {
            let fixture = try XCTUnwrap(fixtures.first { $0["id"] as? String == name })
            let body = try XCTUnwrap(fixture["requestBody"] as? NSDictionary)
            let submission = try makeVouchaDecoder().decode(
                NativeMembershipVerificationSubmission.self, from: JSONSerialization.data(withJSONObject: body)
            )
            guard case .created = try await transport.submitVerification(submission) else {
                return XCTFail("Expected an accepted submission for \(name)")
            }
            let request = try XCTUnwrap(wire.captured.last)
            XCTAssertEqual(request.httpMethod, fixture["method"] as? String)
            XCTAssertEqual(request.url?.path, fixture["path"] as? String)
            let posted = try JSONSerialization.jsonObject(with: XCTUnwrap(request.httpBody)) as? NSDictionary
            XCTAssertEqual(posted, body, name)
        }
    }

    func testRepeatedIntentOutageKeepsTheOriginalKeyOnExplicitRetry() async throws {
        let unavailable = Reply(status: 503, body: Data("{}".utf8))
        let api = try client([identity(), unavailable, unavailable, fixture("purchase-intent.conflict", 409)])
        let active = try await session(api)
        do {
            _ = try await start(active)
            XCTFail("Intent failed twice")
        } catch VouchaError.api(503, _) {}
        XCTAssertEqual(wire.captured.count, 3)
        let outcome = try await start(active)
        XCTAssertEqual(outcome.refusal, .conflict)
        let sent = try wire.captured.dropFirst().map { request in
            try JSONSerialization.jsonObject(with: XCTUnwrap(request.httpBody)) as? [String: String]
        }
        XCTAssertEqual(sent.compactMap { $0?["idempotency_key"] }, [key, key, key])
        XCTAssertTrue(store.launches.isEmpty)
    }

    func testRetryAfterPreventsImmediateRetryWithoutLosingTheIntentKey() async throws {
        let unavailable = Reply(status: 503, body: Data("{}".utf8), headers: ["Retry-After": "60"])
        let api = try client([identity(), unavailable, fixture("purchase-intent.conflict", 409)])
        let active = try await session(api)
        do {
            _ = try await start(active)
            XCTFail("Server requested a delay")
        } catch MembershipPurchaseError.retryLater(503, "60") {}
        XCTAssertEqual(wire.captured.count, 2)
        let outcome = try await start(active)
        XCTAssertEqual(outcome.idempotencyKey, key)
        XCTAssertEqual(outcome.refusal, .conflict)
        XCTAssertTrue(store.launches.isEmpty)
    }

    func testDefinitivelyUnpaidLaunchCanReuseTheAttempt() async throws {
        try await assertRetryAfterStoreError(MembershipPurchaseError.storeUnavailableBeforePayment, expectedKey: key)
    }

    func testCancelledStoreLaunchDiscardsTheAttempt() async throws {
        try await assertRetryAfterStoreError(CancellationError(), expectedKey: nextKey)
    }

    func testUncertainStoreOutcomeDiscardsTheAttempt() async throws {
        try await assertRetryAfterStoreError(URLError(.networkConnectionLost), expectedKey: nextKey)
    }

    private func assertRetryAfterStoreError(_ failure: Error, expectedKey: String) async throws {
        let api = try client([
            identity(),
            fixture("purchase-intent.apple", 201),
            fixture("purchase-intent.conflict", 409)
        ])
        let active = try await session(api)
        store.onLaunch = { throw failure }
        do {
            _ = try await start(active)
            XCTFail("Store launch failed")
        } catch {
            XCTAssertEqual(wire.captured.count, 2)
        }
        let outcome = try await start(active)
        XCTAssertEqual(outcome.refusal, .conflict)
        XCTAssertEqual(outcome.idempotencyKey, expectedKey)
        XCTAssertEqual(store.launches.count, 1)
    }

    func testDelayedPaymentAfterSessionSwitchStaysInOriginalOutbox() async throws {
        let api = try client([identity(), fixture("purchase-intent.apple", 201), identity("user-2")])
        let active = try await session(api)
        store.onLaunch = { api.fenceSessionRequests() }
        do {
            _ = try await start(active)
            XCTFail("The payment belongs to the earlier session")
        } catch is CancellationError {}
        let other = try await session(api, user: "user-2")
        XCTAssertTrue(try other.recoverPendingEvidence().isEmpty)
        let pending = try MembershipEvidenceOutbox(storage: storage).pending(scope: active.transport.evidenceScope)
        XCTAssertEqual(pending.map(\.idempotencyKey), [key])
        XCTAssertEqual(wire.captured.count, 3)
    }

    func testBlankIntentIDDoesNotLaunchTheSheet() async throws {
        let intent = try fixture("purchase-intent.apple")
        let body = String(decoding: intent.body, as: UTF8.self).replacingOccurrences(of: key, with: " ")
        let api = try client([identity(), Reply(status: 201, body: Data(body.utf8))])
        do {
            _ = try await start(session(api))
            XCTFail("Blank intent")
        } catch MembershipPurchaseError.unexpectedResponse {}
        XCTAssertTrue(store.launches.isEmpty)
        XCTAssertEqual(wire.captured.count, 2)
    }

    func testInvalidAcknowledgementsKeepEvidenceWithoutPolling() async throws {
        let pending = try fixture("verification.pending")
        let body = String(decoding: pending.body, as: UTF8.self)
        let blank = body.replacingOccurrences(of: verificationId, with: " ")
        let unknown = body.replacingOccurrences(of: #""pending""#, with: #""unknown""#)
        let api = try client([
            identity(), fixture("purchase-intent.apple", 201),
            Reply(status: 202, body: Data(blank.utf8)), Reply(status: 200, body: Data(unknown.utf8))
        ])
        let active = try await session(api)
        do {
            _ = try await start(active)
            XCTFail("Blank verification ID")
        } catch MembershipPurchaseError.unexpectedResponse {}
        let retry = try XCTUnwrap(active.recoverPendingEvidence().first)
        do {
            _ = try await retry.completion.value
            XCTFail("Unknown verification status")
        } catch MembershipPurchaseError.unexpectedResponse {}
        let retained = try MembershipEvidenceOutbox(storage: storage).pending(scope: active.transport.evidenceScope)
        XCTAssertEqual(retained.map(\.idempotencyKey), [key])
        XCTAssertEqual(wire.captured.count, 4)
        XCTAssertEqual(store.launches.count, 1)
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
        let unrelated = try other.recoverPendingEvidence()
        XCTAssertTrue(unrelated.isEmpty)
        api.fenceSessionRequests()
        let resumed = try await session(api)
        let results = try resumed.recoverPendingEvidence()
        let result = try await XCTUnwrap(results.first).completion.value
        XCTAssertFalse(result.sheetRequested)
        XCTAssertTrue(result.replayed)
        XCTAssertEqual(result.verificationStatus, "verified")
        XCTAssertEqual(result.idempotencyKey, key)
        XCTAssertEqual(store.launches.count, 1)
        let cleared = try resumed.recoverPendingEvidence()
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
                "evidence": ["signed_transaction_info": "fixture-signed-transaction"]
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
        let pending = try active.recoverPendingEvidence()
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

    func testRelaunchChecksLaterVerificationsWhileTheFirstIsStillPending() async throws {
        let overview = Data("""
        {"membership":null,"pending":{"grants":0,"switches":[],"financial_operations":[],"verifications":[
          {"id":"\(verificationId)","status":"pending","reason_code":"purchase_pending","provider":"apple_app_store"},
          {"id":"00000000-0000-7000-8000-000000000808","status":"pending","reason_code":null,"provider":"apple_app_store"}
        ]}}
        """.utf8)
        let api = try client([])
        let owner = identity()
        let verified = try fixture("verification-status.verified")
        let me = try fixture("me")
        let held = expectation(description: "First status request is in flight")
        let id = verificationId
        wire.handler = { request, index in
            switch request.url?.lastPathComponent {
            case "identity": return owner
            case "me": return index == 2 ? Reply(status: 200, body: overview) : me
            case id:
                held.fulfill()
                return nil
            default: return verified
            }
        }
        let active = try await session(api)
        let pending = try await active.resumePendingVerifications()
        defer { for item in pending {
            item.completion.cancel()
        } }
        await fulfillment(of: [held], timeout: 5)
        XCTAssertEqual(pending.count, 2)
        let item = try XCTUnwrap(pending.last)
        let status = try await item.completion.value
        XCTAssertEqual(item.verificationId, status.id)
        XCTAssertEqual(status.status, "verified")
        XCTAssertEqual(wire.captured.filter { $0.url?.lastPathComponent == "me" }.count, 2)
        let advanced = String(decoding: verified.body, as: UTF8.self)
            .replacingOccurrences(of: "00000000-0000-7000-8000-000000000808", with: id)
        wire.release(Reply(status: 200, body: Data(advanced.utf8)))
        _ = try await pending[0].completion.value
        XCTAssertTrue(store.launches.isEmpty)
    }

    func testVerificationRefusalIsNotRetriedAndLeavesTheOriginalEvidence() async throws {
        let api = try client([
            identity(), fixture("purchase-intent.apple", 201), Reply(status: 403, body: Data("{}".utf8)),
            fixture("purchase-intent.conflict", 409)
        ])
        let active = try await session(api)
        do {
            _ = try await start(active)
            XCTFail("Server refused evidence")
        } catch VouchaError.forbidden {}
        XCTAssertEqual(wire.captured.count, 3)
        let pending = try MembershipEvidenceOutbox(storage: storage).pending(scope: active.transport.evidenceScope)
        XCTAssertEqual(pending.map(\.idempotencyKey), [key])
        let subsequent = try await start(active)
        XCTAssertEqual(subsequent.idempotencyKey, nextKey)
    }

    func testPendingStatusDoesNotHideOtherSubmissionsOrTheirFailures() async throws {
        let api = try client([])
        let owner = identity()
        let accepted = try fixture("verification.pending", 202)
        let verified = try fixture("verification-status.verified")
        let me = try fixture("me")
        let held = expectation(description: "First payment is still pending")
        let id = verificationId
        wire.handler = { [weak wire] request, index in
            switch request.url?.lastPathComponent {
            case "identity": return owner
            case "me": return me
            case id:
                held.fulfill()
                return nil
            default:
                let data = wire?.captured[index - 1].httpBody ?? Data()
                let body = try? JSONSerialization.jsonObject(with: data) as? [String: Any]
                switch body?["idempotency_key"] as? String {
                case "pending": return accepted
                case "verified": return verified
                default: return Reply(status: 403, body: Data("{}".utf8))
                }
            }
        }
        let active = try await session(api)
        let scope = active.transport.evidenceScope
        let outbox = MembershipEvidenceOutbox(storage: storage)
        for key in ["pending", "failure", "verified"] {
            let body = NativeMembershipVerificationSubmission(
                evidence: .string("example"), idempotencyKey: key,
                provider: "apple_app_store", purchaseIntentId: key
            )
            _ = try outbox.save(body, transaction: key, scope: scope)
        }
        let results = try active.recoverPendingEvidence()
        defer { for result in results {
            result.completion.cancel()
        } }
        XCTAssertEqual(results.map(\.idempotencyKey), ["pending", "failure", "verified"])
        await fulfillment(of: [held], timeout: 5)
        do {
            _ = try await results[1].completion.value
            XCTFail("A refused submission must be visible immediately")
        } catch VouchaError.forbidden {}
        let outcome = try await results[2].completion.value
        XCTAssertEqual(outcome.verificationStatus, "verified")
        XCTAssertEqual(try outbox.pending(scope: scope).map(\.idempotencyKey), ["failure"])
        let advanced = String(decoding: verified.body, as: UTF8.self)
            .replacingOccurrences(of: "00000000-0000-7000-8000-000000000808", with: id)
        wire.release(Reply(status: 200, body: Data(advanced.utf8)))
        _ = try await results[0].completion.value
        XCTAssertTrue(store.launches.isEmpty)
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
