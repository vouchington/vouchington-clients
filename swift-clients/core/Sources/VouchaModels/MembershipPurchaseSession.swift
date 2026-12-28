import Foundation
import VouchaCore

public struct MembershipPurchaseSession: Sendable {
    let transport: any MembershipPurchaseTransport
    private let store: any MembershipStoreAdapter
    private let outbox: MembershipEvidenceOutbox
    private let keys: any MembershipIdempotencyKeys
    let clock: any MembershipPurchaseClock
    let signals: MembershipPurchaseSignals

    public init(
        transport: any MembershipPurchaseTransport,
        store: any MembershipStoreAdapter,
        outbox: MembershipEvidenceOutbox,
        keys: any MembershipIdempotencyKeys,
        clock: any MembershipPurchaseClock,
        signals: MembershipPurchaseSignals = MembershipPurchaseSignals()
    ) {
        self.transport = transport
        self.store = store
        self.outbox = outbox
        self.keys = keys
        self.clock = clock
        self.signals = signals
    }

    public func purchase(
        productId: String,
        provider: String,
        surface: NativeMembershipStore,
        products: [MembershipCatalogProduct],
        overview: NativeMembershipOverview
    ) async throws -> MembershipPurchaseOutcome {
        try transport.checkSession()
        if let refusal = NativeMembershipCatalog.admissionRefusal(
            provider: provider,
            productId: productId,
            store: surface,
            products: products,
            overview: overview
        ) {
            return outcome(key: "", refusal: refusal)
        }
        let key = keys.next()
        let intent = try await createIntent(key: key, productId: productId, provider: provider)
        try transport.checkSession()
        switch intent {
        case let .conflict(conflict):
            return outcome(
                key: key,
                refusal: .conflict,
                eligibleAt: conflict.eligibleAt,
                destination: conflict.management.destination
            )
        case let .created(response):
            guard response.purchaseIntent.productId == productId, response.purchaseIntent.provider == provider else {
                throw MembershipPurchaseError.unexpectedResponse
            }
            return try await finish(
                key: key,
                response: response,
                surface: surface,
                products: products,
                overview: overview
            )
        }
    }

    private func finish(
        key: String,
        response: NativeMembershipPurchaseIntentResponse,
        surface: NativeMembershipStore,
        products: [MembershipCatalogProduct],
        overview: NativeMembershipOverview
    ) async throws -> MembershipPurchaseOutcome {
        let intent = response.purchaseIntent
        if let refusal = NativeMembershipCatalog.refusal(
            for: intent,
            products: products,
            store: surface,
            overview: overview
        ) {
            return outcome(key: key, refusal: refusal)
        }
        try Task.checkCancellation()
        try transport.checkSession()
        let purchased = try await store.purchase(launch: intent.launch)
        let body = NativeMembershipVerificationSubmission(
            evidence: purchased.evidence,
            idempotencyKey: key,
            provider: intent.provider,
            purchaseIntentId: intent.id
        )
        let saved = try outbox.save(body, transaction: purchased.transactionIdentity, scope: transport.evidenceScope)
        let accepted = try await deliver(saved)
        return try await resolve(accepted, body: saved, sheetRequested: true)
    }

    /// Signed-in callers can resume an interrupted submission without purchasing again.
    public func recoverPendingEvidence() async throws -> [MembershipPurchaseOutcome] {
        try transport.checkSession()
        var submitted: [(NativeMembershipVerificationSubmission, MembershipVerificationSubmissionResult)] = []
        var firstFailure: Error?
        // A pending purchase can stay pending for days. Submit the other records before polling.
        for body in try outbox.pending(scope: transport.evidenceScope) {
            try transport.checkSession()
            do {
                let result = try await deliver(body)
                submitted.append((body, result))
            } catch is CancellationError {
                throw CancellationError()
            } catch {
                if firstFailure == nil { firstFailure = error }
            }
        }
        if let firstFailure { throw firstFailure }
        var outcomes: [MembershipPurchaseOutcome] = []
        for (body, result) in submitted {
            let outcome = try await resolve(result, body: body, sheetRequested: false)
            outcomes.append(outcome)
        }
        return outcomes
    }

}

extension MembershipPurchaseSession {
    private func createIntent(
        key: String,
        productId: String,
        provider: String
    ) async throws -> MembershipIntentSubmission {
        let body = NativeMembershipIntentBody(idempotencyKey: key, productId: productId, provider: provider)
        return try await retryTransientFailure { try await transport.createIntent(body) }
    }

    private func retryTransientFailure<Value>(_ submit: () async throws -> Value) async throws -> Value {
        do {
            return try await submit()
        } catch {
            switch error {
            case let error as URLError where error.code != .cancelled: break
            case let VouchaError.network(error) where error.code != .cancelled: break
            case let VouchaError.api(status, _) where (500 ... 599).contains(status): break
            default: throw error
            }
            try transport.checkSession()
            return try await submit()
        }
    }

    private func deliver(
        _ body: NativeMembershipVerificationSubmission
    ) async throws -> MembershipVerificationSubmissionResult {
        try Task.checkCancellation()
        try transport.checkSession()
        let submitted = try await retryTransientFailure { try await transport.submitVerification(body) }
        try transport.checkSession()
        let accepted = submitted.verification
        guard accepted.provider == body.provider, !accepted.id.isEmpty else {
            throw MembershipPurchaseError.unexpectedResponse
        }
        try outbox.remove(body, scope: transport.evidenceScope)
        return submitted
    }

    private func resolve(
        _ submitted: MembershipVerificationSubmissionResult,
        body: NativeMembershipVerificationSubmission,
        sheetRequested: Bool
    ) async throws -> MembershipPurchaseOutcome {
        let verification = try await resolve(submitted)
        try transport.checkSession()
        return outcome(
            key: body.idempotencyKey,
            sheetRequested: sheetRequested,
            status: verification.status,
            reason: verification.reasonCode,
            replayed: submitted.replayed
        )
    }

    private func resolve(
        _ submitted: MembershipVerificationSubmissionResult
    ) async throws -> NativeMembershipVerification {
        let initial = submitted.verification
        if MembershipVerificationPolling.isTerminal(status: initial.status, reasonCode: initial.reasonCode) {
            try await refreshMembership()
            return initial
        }
        return try await poll(id: initial.id, provider: initial.provider)
    }
}
