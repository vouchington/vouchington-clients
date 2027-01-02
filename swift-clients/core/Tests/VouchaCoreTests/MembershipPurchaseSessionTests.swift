import Foundation
import VouchaCore
@testable import VouchaModels
import XCTest

final class MembershipPurchaseSessionTests: XCTestCase {
    func testInvalidIntentDoesNotLeaveAnUnsendableRequestOrAcceptedReplay() async throws {
        let harness = try Harness(intent: .created(purchase("native.memberships.purchase-intent.apple.default")))
        let owner = AppleTransactionOwnership.purchased(appAccountToken: UUID())
        harness.transport.submitError = VouchaError.apiMessage(
            statusCode: 422, preconditionCode: "INVALID_INPUT", message: "fixture"
        )
        do {
            _ = try await harness.session.submitAppleObservation(
                transactionID: 12, signedTransaction: "fixture.foreign", ownership: owner
            )
            XCTFail("Refused evidence must not finish the transaction")
        } catch VouchaError.apiMessage(422, "INVALID_INPUT", _) {}
        XCTAssertTrue(try harness.session.recoverPendingEvidence().isEmpty)
        harness.transport.submissions = try [.created(verification("native.memberships.verification.pending.default"))]
        _ = try await harness.session.submitAppleObservation(
            transactionID: 12, signedTransaction: "fixture.foreign", ownership: owner
        )
        XCTAssertEqual(harness.transport.verificationBodies.map(\.idempotencyKey), ["idem-1", "idem-2"])
    }

    func testChangedSignatureCanArriveWhileEarlierEvidenceIsStillPending() async throws {
        let harness = try Harness(intent: .created(purchase("native.memberships.purchase-intent.apple.default")))
        harness.transport.submitError = CancellationError()
        do {
            _ = try await harness.session.submitAppleObservation(
                transactionID: 12, signedTransaction: "fixture.first", ownership: .familyShared
            )
            XCTFail("Expected interrupted delivery")
        } catch is CancellationError {}
        let accepted = try verification("native.memberships.verification.pending.default")
        harness.transport.submissions = [.created(accepted), .replayed(accepted)]
        for signature in ["fixture.revoked", "fixture.revoked"] {
            _ = try await harness.session.submitAppleObservation(
                transactionID: 12, signedTransaction: signature, ownership: .familyShared
            )
        }
        XCTAssertEqual(harness.transport.verificationBodies.map(\.idempotencyKey), ["idem-1", "idem-2", "idem-2"])
        XCTAssertEqual(
            try harness.outbox.pending(scope: harness.transport.evidenceScope).map(\.idempotencyKey),
            ["idem-1"]
        )
    }

    func testFamilyObservationOmitsIntentAndStopsAtAcceptance() async throws {
        let harness = try Harness(intent: .created(purchase("native.memberships.purchase-intent.apple.default")))
        harness.transport.submissions = try [.created(verification("native.memberships.verification.pending.default"))]
        let result = try await harness.session.submitAppleObservation(
            transactionID: 42, signedTransaction: "fixture.family.signature", ownership: .familyShared
        )
        XCTAssertEqual(result.verification.status, "pending")
        let body = try XCTUnwrap(harness.transport.verificationBodies.first)
        let encoder = JSONEncoder()
        encoder.keyEncodingStrategy = .convertToSnakeCase
        let json = try XCTUnwrap(JSONSerialization.jsonObject(with: encoder.encode(body)) as? [String: Any])
        XCTAssertNil(json["purchase_intent_id"])
        XCTAssertEqual(json["evidence"] as? [String: String], ["signed_transaction_info": "fixture.family.signature"])
        XCTAssertTrue(harness.store.launches.isEmpty)
        XCTAssertTrue(try harness.outbox.pending(scope: harness.transport.evidenceScope).isEmpty)
    }

    func testFailedTransactionsKeepOneSafeCategoryOrReportMixedCauses() async throws {
        let harness = try Harness(intent: .created(purchase("native.memberships.purchase-intent.apple.default")))
        let rejected = NativeMembershipVerificationResponse(verification: NativeMembershipVerification(
            createdAt: "2026-09-10T00:00:00.000Z", id: "example", provider: "apple_app_store",
            reasonCode: "wrong_account", status: "rejected"
        ))
        let single = try await harness.session.finishAppleRestore([.success(.replayed(rejected))])
        XCTAssertEqual(single.failure, .rejected)
        let partial = try await harness.session.finishAppleRestore([
            .failure(VouchaError.api(statusCode: 429, preconditionCode: "private")),
            .failure(AppleRestoreFailure.missingAccountToken)
        ])
        XCTAssertEqual(partial.failure, .mixed)
        XCTAssertEqual(harness.transport.membershipCalls, 2)
    }

    func testRestoreWaitsForAcceptedVerificationBeforeFinalMembershipRead() async throws {
        let harness = try Harness(intent: .created(purchase("native.memberships.purchase-intent.apple.default")))
        let pending = try verification("native.memberships.verification.pending.default")
        let verified = try verification("native.memberships.verification-status.verified.default")
        harness.transport.statuses = [pending, verified]
        harness.transport.onVerification = { XCTAssertEqual(harness.transport.membershipCalls, 0) }
        let result = try await harness.session.finishAppleRestore([.success(.created(pending))])
        XCTAssertNil(result.failure)
        XCTAssertEqual(harness.clock.sleeps, [1])
        XCTAssertTrue(harness.transport.statuses.isEmpty)
        XCTAssertEqual(harness.transport.membershipCalls, 1)
        XCTAssertTrue(harness.store.launches.isEmpty)
        let foreign = try verification("native.memberships.verification-status.rejected.default")
        let partial = try await harness.session.finishAppleRestore([.success(.created(foreign))])
        XCTAssertEqual(partial.failure, .verification)
    }

    @MainActor
    func testVerifiedReplayRefreshesMembershipWhileAnotherObservationIsPending() async throws {
        let harness = try Harness(intent: .created(purchase("native.memberships.purchase-intent.apple.default")))
        let pending = try verification("native.memberships.verification.pending.default")
        let verified = try verification("native.memberships.verification-status.verified.default")
        harness.transport.statuses = [verified]
        let gate = AsyncStream<Void>.makeStream()
        harness.transport.waitForProgress = gate.stream
        let result = try await harness.session.finishAppleRestore([
            .success(.created(pending)), .success(.replayed(verified))
        ]) { _ in
            XCTAssertEqual(harness.transport.membershipCalls, 1)
            gate.continuation.finish()
        }
        XCTAssertNil(result.failure)
        XCTAssertEqual(harness.transport.membershipCalls, 2)
    }

    func testRepeatedRestoreReplaysAcceptedEvidenceButForwardsARevocationSeparately() async throws {
        let harness = try Harness(intent: .created(purchase("native.memberships.purchase-intent.apple.default")))
        let accepted = try verification("native.memberships.verification.pending.default")
        harness.transport.submissions = [.created(accepted), .replayed(accepted), .created(accepted)]
        for signature in ["fixture.active", "fixture.active", "fixture.revoked"] {
            _ = try await harness.session.submitAppleObservation(
                transactionID: 42, signedTransaction: signature, ownership: .familyShared
            )
            XCTAssertTrue(try harness.outbox.pending(scope: harness.transport.evidenceScope).isEmpty)
        }
        let bodies = harness.transport.verificationBodies
        XCTAssertEqual(bodies.map(\.idempotencyKey), ["idem-1", "idem-1", "idem-3"])
        let other = NativeMembershipVerificationSubmission(
            evidence: bodies[0].evidence, idempotencyKey: "other", provider: "apple_app_store", purchaseIntentId: nil
        )
        let saved = try harness.outbox.save(other, transaction: "42", scope: "second-account")
        XCTAssertEqual(saved.idempotencyKey, "other")
    }

    func testPurchasedObservationReusesOriginalIntentAndOutboxKeyAfterInterruption() async throws {
        let harness = try Harness(intent: .created(purchase("native.memberships.purchase-intent.apple.default")))
        let token = UUID()
        harness.transport.submitError = CancellationError()
        let session = harness.session
        do {
            _ = try await session.submitAppleObservation(
                transactionID: 7, signedTransaction: "fixture.direct.signature",
                ownership: .purchased(appAccountToken: token)
            )
            XCTFail("Expected interrupted delivery")
        } catch is CancellationError {}
        XCTAssertTrue(try harness.outbox.pending(scope: "another-account").isEmpty)
        harness.transport.submissions = try [.replayed(verification("native.memberships.verification.pending.default"))]
        let result = try await session.submitAppleObservation(
            transactionID: 7, signedTransaction: "fixture.direct.signature",
            ownership: .purchased(appAccountToken: token)
        )
        XCTAssertTrue(result.replayed)
        XCTAssertEqual(harness.transport.verificationBodies.map(\.idempotencyKey), ["idem-1", "idem-1"])
        XCTAssertEqual(harness.transport.verificationBodies.last?.purchaseIntentId, token.uuidString.lowercased())
        XCTAssertTrue(harness.store.launches.isEmpty)
    }

    func testObservationRejectsMissingEvidenceAndExpiredSessionBeforeSaving() async throws {
        let harness = try Harness(intent: .created(purchase("native.memberships.purchase-intent.apple.default")))
        do {
            _ = try await harness.session.submitAppleObservation(
                transactionID: 42, signedTransaction: " ", ownership: .familyShared
            )
            XCTFail("Expected missing evidence")
        } catch MembershipPurchaseError.unexpectedResponse {}
        harness.transport.isCurrent = false
        XCTAssertThrowsError(try harness.session.checkAppleSession())
        do {
            _ = try await harness.session.submitAppleObservation(
                transactionID: 42, signedTransaction: "fixture.family.signature", ownership: .familyShared
            )
            XCTFail("Expected stale session")
        } catch is CancellationError {}
        XCTAssertTrue(harness.keys.issued.isEmpty)
        XCTAssertTrue(harness.transport.verificationBodies.isEmpty)
    }

    func testStoreUpdateInterruptsAnAlreadySleepingPoll() async throws {
        let signals = MembershipPurchaseSignals()
        let clock = MembershipSignallingClock(signals: signals)
        let revision = signals.revision
        try await signals.wait(after: revision, seconds: 15, clock: clock)
        // A second payment's read started before the same signal and finished after it.
        let other = MembershipManualClock(now: Date())
        try await signals.wait(after: revision, seconds: 15, clock: other)
        XCTAssertTrue(other.sleeps.isEmpty)
        try await signals.wait(after: signals.revision, seconds: 15, clock: other)
        XCTAssertEqual(other.sleeps, [15])
    }

    func testAccountChangeDuringTerminalReadSuppressesMembershipRefresh() async throws {
        let harness = try Harness(intent: .created(purchase("native.memberships.purchase-intent.apple.default")))
        harness.transport.submissions = try [.created(verification("native.memberships.verification.pending.default"))]
        harness.transport.statuses = try [verification("native.memberships.verification-status.verified.default")]
        harness.transport.onVerification = { harness.transport.isCurrent = false }
        do {
            _ = try await harness.purchase(overview: harness.empty)
            XCTFail("A terminal result from a previous session must not be returned")
        } catch is CancellationError {}
        XCTAssertEqual(harness.transport.membershipCalls, 0)
    }

    func testConflictDoesNotOpenASheetOrPortal() async throws {
        let conflict = try makeVouchaDecoder().decode(
            NativeMembershipPurchaseConflict.self,
            from: nativeMembershipFixture("native.memberships.purchase-intent.conflict.default")
        )
        let harness = try Harness(intent: .conflict(conflict))
        let outcome = try await harness.purchase(overview: harness.empty)
        XCTAssertFalse(outcome.sheetRequested)
        XCTAssertEqual(outcome.refusal, .conflict)
        XCTAssertEqual(outcome.eligibleAt, "2027-01-01T00:00:00.000Z")
        XCTAssertEqual(outcome.managementDestination, "billing_portal")
        XCTAssertTrue(harness.store.launches.isEmpty)
        XCTAssertFalse(outcome.managementDestination?.contains("http") ?? false)
    }

    func testUnrelatedAppleAccountTokenCannotPresentAPayment() async throws {
        let source = try purchase("native.memberships.purchase-intent.apple.default").purchaseIntent
        let mismatch = NativeMembershipPurchaseIntent(
            id: UUID().uuidString, launch: source.launch, productId: source.productId,
            provider: source.provider, replayed: false
        )
        let harness = try Harness(intent: .created(NativeMembershipPurchaseIntentResponse(purchaseIntent: mismatch)))
        do {
            _ = try await harness.purchase(overview: harness.empty)
            XCTFail("Expected the account token to match the admitted intent")
        } catch MembershipPurchaseError.unexpectedResponse {}
        XCTAssertTrue(harness.store.launches.isEmpty)
        XCTAssertTrue(harness.transport.verificationBodies.isEmpty)
    }

    func testInterruptedSubmissionLeavesTheTransactionUnfinished() async throws {
        let harness = try Harness(intent: .created(purchase("native.memberships.purchase-intent.apple.default")))
        harness.transport.submitError = CancellationError()
        do {
            _ = try await harness.purchase(overview: harness.empty)
            XCTFail("Expected interrupted submission")
        } catch is CancellationError {}
        XCTAssertTrue(harness.store.finished.isEmpty)
        XCTAssertEqual(try harness.outbox.pending(scope: harness.transport.evidenceScope).count, 1)
    }

    func testAdmittedApplePurchasePostsFixtureEvidenceAndRemovesTheOutbox() async throws {
        let harness = try Harness(intent: .created(purchase("native.memberships.purchase-intent.apple.default")))
        harness.transport.submissions = try [.created(verification("native.memberships.verification.pending.default"))]
        harness.transport.statuses = try [verification("native.memberships.verification-status.verified.default")]
        harness.transport.onVerification = {
            XCTAssertEqual(harness.store.finished, ["transaction-1"])
        }
        let outcome = try await harness.purchase(overview: harness.empty)
        XCTAssertTrue(outcome.sheetRequested)
        XCTAssertEqual(outcome.verificationStatus, "verified")
        XCTAssertFalse(outcome.replayed)
        XCTAssertEqual(harness.store.launches.count, 1)
        XCTAssertEqual(harness.keys.issued, ["idem-1"])
        let body = try XCTUnwrap(harness.transport.verificationBodies.first)
        XCTAssertEqual(body.idempotencyKey, "idem-1")
        XCTAssertEqual(body.purchaseIntentId, "00000000-0000-7000-8000-000000000803")
        XCTAssertEqual(body.provider, "apple_app_store")
        let stored = try harness.outbox.pending(scope: harness.transport.evidenceScope)
            .contains { $0.idempotencyKey == "idem-1" }
        XCTAssertFalse(stored)
        let launch = try JSONEncoder().encode(harness.store.launches[0])
        XCTAssertTrue(String(decoding: launch, as: UTF8.self).contains("00000000-0000-7000-8000-000000000803"))
    }

    func testStripeAndMismatchedLaunchesDoNotOpenBilling() async throws {
        let cases: [(String, NativeMembershipStore, String)] = [
            ("native.memberships.purchase-intent.stripe.default", .appleIOS, "unused"),
            ("native.memberships.purchase-intent.google.default", .googlePlay, "voucha.plus.monthly"),
            ("native.memberships.purchase-intent.google.default", .googlePlay, "offer_id"),
            ("native.memberships.purchase-intent.microsoft.default", .microsoftStore, "9NBLGGH4V0Q1"),
            ("native.memberships.purchase-intent.microsoft.default", .microsoftStore, "0010")
        ]
        for (name, surface, field) in cases {
            let raw = try String(decoding: nativeMembershipFixture(name), as: UTF8.self)
                .replacingOccurrences(of: field, with: "other")
            let response = try makeVouchaDecoder().decode(
                NativeMembershipPurchaseIntentResponse.self, from: Data(raw.utf8)
            )
            let harness = try Harness(intent: .created(response))
            harness.store.onLaunch = { throw CancellationError() }
            let outcome = try await harness.purchase(overview: harness.empty, surface: surface)
            XCTAssertFalse(outcome.sheetRequested, name)
            XCTAssertNotNil(outcome.refusal, name)
            XCTAssertTrue(harness.store.launches.isEmpty, name)
        }
    }

    func testReplacementAndReplayAndRetryReuseTheAttemptKey() async throws {
        let lifecycle = try decodeOverview("native.memberships.me.lifecycle.default")
        let blocked = try Harness(intent: .created(purchase("native.memberships.purchase-intent.apple.default")))
        let blockedOutcome = try await blocked.purchase(overview: lifecycle)
        XCTAssertEqual(blockedOutcome.refusal, .replacementUnavailable)
        XCTAssertTrue(blocked.store.launches.isEmpty)

        let replay = try Harness(intent: .created(purchase("native.memberships.purchase-intent.apple.default")))
        replay.transport
            .submissions = try [.replayed(verification("native.memberships.verification-status.verified.default"))]
        let replayed = try await replay.purchase(overview: replay.empty)
        XCTAssertTrue(replayed.replayed)
        XCTAssertEqual(replay.store.finished, ["transaction-1"])
        XCTAssertEqual(replayed.verificationStatus, "verified")
        let replayStored = try replay.outbox.pending(scope: replay.transport.evidenceScope)
            .contains { $0.idempotencyKey == "idem-1" }
        XCTAssertFalse(replayStored)

        let retried = try Harness(intent: .created(purchase("native.memberships.purchase-intent.apple.default")))
        retried.transport.submitError = URLError(.networkConnectionLost)
        retried.transport
            .submissions = try [.created(verification("native.memberships.verification-status.verified.default"))]
        let retriedOutcome = try await retried.purchase(overview: retried.empty)
        XCTAssertEqual(retried.transport.verificationBodies.map(\.idempotencyKey), ["idem-1", "idem-1"])
        XCTAssertEqual(retriedOutcome.verificationStatus, "verified")
        let retriedStored = try retried.outbox.pending(scope: retried.transport.evidenceScope)
            .contains { $0.idempotencyKey == "idem-1" }
        XCTAssertFalse(retriedStored)
    }

    func testPollingBacksOffByAttemptAndRefreshesOnForeground() async throws {
        let pending = try verification("native.memberships.verification-status.pending.default")
        let verified = try verification("native.memberships.verification-status.verified.default")
        let harness = try Harness(intent: .created(purchase("native.memberships.purchase-intent.apple.default")))
        harness.transport.submissions = [.created(pending)]
        harness.transport.statuses = Array(repeating: pending, count: 9) + [verified]
        let outcome = try await harness.purchase(overview: harness.empty)
        XCTAssertEqual(harness.clock.sleeps, [1, 2, 4, 8, 15, 15, 15, 15, 15])
        XCTAssertEqual(outcome.verificationStatus, "verified")

        let scheduled = try Harness(intent: .created(purchase("native.memberships.purchase-intent.apple.default")))
        scheduled.transport.submissions = [.created(pending)]
        scheduled.transport.statuses = try [pendingVerification(reason: "purchase_pending"), verified]
        _ = try await scheduled.purchase(overview: scheduled.empty)
        XCTAssertEqual(scheduled.clock.sleeps, [1])

        let foreground = try Harness(intent: .created(purchase("native.memberships.purchase-intent.apple.default")))
        foreground.transport.submissions = [.created(pending)]
        foreground.transport.statuses = [pending, verified]
        foreground.transport.onVerification = { foreground.signals.noteForeground() }
        _ = try await foreground.purchase(overview: foreground.empty)
        XCTAssertTrue(foreground.clock.sleeps.isEmpty)
    }

    func testReplayRefreshesMembershipAndPendingPollingSurvivesAFailedHint() async throws {
        let replay = try Harness(intent: .created(purchase("native.memberships.purchase-intent.apple.default")))
        replay.transport
            .submissions = try [.replayed(verification("native.memberships.verification-status.verified.default"))]
        let replayed = try await replay.purchase(overview: replay.empty)
        XCTAssertTrue(replayed.replayed)
        XCTAssertEqual(replay.transport.membershipCalls, 1)

        let pending = try verification("native.memberships.verification-status.pending.default")
        let verified = try verification("native.memberships.verification-status.verified.default")
        let interrupted = try Harness(intent: .created(purchase("native.memberships.purchase-intent.apple.default")))
        interrupted.transport.submissions = [.created(pending)]
        interrupted.transport.statuses = [pending, verified]
        interrupted.transport.membershipError = URLError(.networkConnectionLost)
        let outcome = try await interrupted.purchase(overview: interrupted.empty)
        XCTAssertEqual(outcome.verificationStatus, "verified")
        XCTAssertEqual(interrupted.clock.sleeps, [1])
    }
}

private final class Harness {
    let transport: ScriptedTransport
    let store = MembershipRecordingStore()
    let storage = MembershipEvidenceStorageDouble()
    var outbox: MembershipEvidenceOutbox {
        MembershipEvidenceOutbox(storage: storage)
    }

    let keys = MembershipQueueKeys(values: ["idem-1", "idem-2", "idem-3"])
    let clock = MembershipManualClock(now: Date(timeIntervalSince1970: 0))
    let signals = MembershipPurchaseSignals()
    let empty: NativeMembershipOverview
    let products: [MembershipCatalogProduct]

    init(intent: MembershipIntentSubmission) throws {
        transport = ScriptedTransport(intent: intent)
        empty = try decodeOverview("native.memberships.me.default")
        products = try makeVouchaDecoder().decode(
            MembershipPlansResponse.self,
            from: nativeMembershipFixture("native.memberships.plans.default")
        ).products
    }

    var session: MembershipPurchaseSession {
        MembershipPurchaseSession(
            transport: transport,
            store: store,
            outbox: outbox,
            keys: keys,
            clock: clock,
            signals: signals
        )
    }

    func purchase(
        overview: NativeMembershipOverview,
        surface: NativeMembershipStore = .appleIOS
    ) async throws -> MembershipPurchaseOutcome {
        try await session.purchase(
            productId: transport.intentProductId,
            provider: transport.intentProvider,
            surface: surface,
            products: products,
            overview: overview
        )
    }
}

private final class ScriptedTransport: MembershipPurchaseTransport, @unchecked Sendable {
    let evidenceScope = "test-account"
    var isCurrent = true
    func checkSession() throws {
        if !isCurrent { throw CancellationError() }
    }

    var intent: MembershipIntentSubmission
    var submissions: [MembershipVerificationSubmissionResult] = []
    var statuses: [NativeMembershipVerificationResponse] = []
    var overviews: [NativeMembershipOverview] = []
    var submitError: Error?
    var membershipError: Error?
    var onVerification: () -> Void = {}
    var waitForProgress: AsyncStream<Void>?
    private(set) var membershipCalls = 0
    private(set) var verificationBodies: [NativeMembershipVerificationSubmission] = []
    private var submitCount = 0

    init(intent: MembershipIntentSubmission) {
        self.intent = intent
    }

    var intentProductId: String {
        if case let .created(response) = intent {
            return response.purchaseIntent.productId
        }
        return "00000000-0000-7000-8000-000000000701"
    }

    var intentProvider: String {
        if case let .created(response) = intent {
            return response.purchaseIntent.provider
        }
        return "apple_app_store"
    }

    func createIntent(_ body: NativeMembershipIntentBody) async throws -> MembershipIntentSubmission {
        _ = body
        return intent
    }

    func submitVerification(
        _ body: NativeMembershipVerificationSubmission
    ) async throws -> MembershipVerificationSubmissionResult {
        verificationBodies.append(body)
        submitCount += 1
        if submitCount == 1, let submitError {
            throw submitError
        }
        return submissions.removeFirst()
    }

    func verification(id: String) async throws -> NativeMembershipVerificationResponse {
        if let waitForProgress { for await _ in waitForProgress {} }
        onVerification()
        onVerification = {}
        // The published status fixtures represent separate purchases. Model one evolving record here.
        let status = statuses.removeFirst().verification
        return NativeMembershipVerificationResponse(verification: NativeMembershipVerification(
            createdAt: status.createdAt, id: id, provider: status.provider,
            reasonCode: status.reasonCode, status: status.status
        ))
    }

    func membership() async throws -> NativeMembershipOverview {
        membershipCalls += 1
        if let membershipError {
            throw membershipError
        }
        return overviews.isEmpty ? try decodeOverview("native.memberships.me.default") : overviews[0]
    }
}

private func verification(_ name: String) throws -> NativeMembershipVerificationResponse {
    try makeVouchaDecoder().decode(
        NativeMembershipVerificationResponse.self,
        from: nativeMembershipFixture(name)
    )
}
