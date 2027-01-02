import Foundation
import VouchaCore

extension MembershipPurchaseSession {
    func poll(id: String, provider: String) async throws -> NativeMembershipVerification {
        let status = try await terminalVerification(id: id, provider: provider)
        try await refreshMembership()
        try transport.checkSession()
        return status
    }

    func terminalVerification(id: String, provider: String) async throws -> NativeMembershipVerification {
        var attempt = 0
        while true {
            try transport.checkSession()
            let revision = signals.revision
            let status = try await transport.verification(id: id).verification
            try transport.checkSession()
            guard status.id == id, valid(status, provider: provider) else {
                throw MembershipPurchaseError.unexpectedResponse
            }
            if MembershipVerificationPolling.isTerminal(status: status.status, reasonCode: status.reasonCode) {
                return status
            }
            try await signals.wait(
                after: revision,
                seconds: MembershipVerificationPolling.delaySeconds(attempt: attempt),
                clock: clock
            )
            attempt += 1
        }
    }

    /// After acceptance the server owns recovery, including after a relaunch on another device.
    /// Callers observe and cancel each status task independently.
    public func resumePendingVerifications() async throws -> [
        (verificationId: String, completion: Task<NativeMembershipVerification, Error>)
    ] {
        try transport.checkSession()
        let pending = try await transport.membership().pending.verifications
        try transport.checkSession()
        return pending.filter {
            !MembershipVerificationPolling.isTerminal(status: $0.status, reasonCode: $0.reasonCode)
        }.map { item in
            (item.id, Task {
                guard !item.id.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else {
                    throw MembershipPurchaseError.unexpectedResponse
                }
                return try await poll(id: item.id, provider: item.provider)
            })
        }
    }

    /// Each payment has its own completion. Callers own and cancel the tasks on dismissal.
    public func recoverPendingEvidence() throws -> [
        (idempotencyKey: String, completion: Task<MembershipPurchaseOutcome, Error>)
    ] {
        try transport.checkSession()
        let pending = try outbox.pending(scope: transport.evidenceScope)
        try transport.checkSession()
        return pending.map { body in
            (body.idempotencyKey, Task {
                let submitted = try await deliver(body)
                return try await resolve(submitted, body: body, sheetRequested: false)
            })
        }
    }

    func deliver(
        _ body: NativeMembershipVerificationSubmission
    ) async throws -> MembershipVerificationSubmissionResult {
        try Task.checkCancellation()
        try transport.checkSession()
        let submitted: MembershipVerificationSubmissionResult
        do {
            submitted = try await retryTransientFailure { try await transport.submitVerification(body) }
        } catch {
            if body.provider == "apple_app_store", body.purchaseIntentId != nil {
                switch error {
                case VouchaError.api(422, "INVALID_INPUT"), VouchaError.apiMessage(422, "INVALID_INPUT", _):
                    // A StoreKit account can own purchases from another signed-in Voucha account.
                    try transport.checkSession()
                    try outbox.remove(body, scope: transport.evidenceScope, accepted: false)
                default: break
                }
            }
            throw error
        }
        try transport.checkSession()
        let accepted = submitted.verification
        guard valid(accepted, provider: body.provider) else {
            throw MembershipPurchaseError.unexpectedResponse
        }
        try outbox.remove(body, scope: transport.evidenceScope)
        return submitted
    }

    func resolve(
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

    private func valid(_ item: NativeMembershipVerification, provider: String) -> Bool {
        item.provider == provider && !item.id.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty &&
            ["pending", "verified", "conflict", "rejected"].contains(item.status)
    }

    func refreshMembership() async throws {
        do {
            _ = try await transport.membership()
        } catch is CancellationError {
            throw CancellationError()
        } catch {
            return
        }
    }

    func outcome(
        key: String,
        refusal: MembershipPurchaseRefusal? = nil,
        eligibleAt: String? = nil,
        destination: String? = nil,
        sheetRequested: Bool = false,
        status: String? = nil,
        reason: String? = nil,
        replayed: Bool = false
    ) -> MembershipPurchaseOutcome {
        MembershipPurchaseOutcome(
            sheetRequested: sheetRequested,
            idempotencyKey: key,
            refusal: refusal,
            eligibleAt: eligibleAt,
            managementDestination: destination,
            verificationStatus: status,
            verificationReason: reason,
            replayed: replayed
        )
    }

    func canRetry(_ error: Error, immediately: Bool) -> Bool {
        if immediately, case MembershipPurchaseError.retryLater = error { return false }
        return switch error {
        case let error as URLError, let VouchaError.network(error):
            [
                .timedOut,
                .networkConnectionLost,
                .notConnectedToInternet,
                .cannotConnectToHost,
                .cannotFindHost,
                .dnsLookupFailed
            ].contains(error.code)
        case let VouchaError.api(status, _), let MembershipPurchaseError.retryLater(status, _):
            [500, 502, 503, 504].contains(status)
        default: false
        }
    }

    func retryTransientFailure<Value>(_ submit: () async throws -> Value) async throws -> Value {
        do {
            return try await submit()
        } catch where canRetry(error, immediately: true) {
            try transport.checkSession()
            return try await submit()
        }
    }
}
