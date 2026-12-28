import Foundation

extension MembershipPurchaseSession {
    func poll(id: String, provider: String) async throws -> NativeMembershipVerification {
        var attempt = 0
        while true {
            try transport.checkSession()
            let status = try await transport.verification(id: id).verification
            guard status.id == id, status.provider == provider else {
                throw MembershipPurchaseError.unexpectedResponse
            }
            if MembershipVerificationPolling.isTerminal(status: status.status, reasonCode: status.reasonCode) {
                try await refreshMembership()
                return status
            }
            try await signals.wait(seconds: MembershipVerificationPolling.delaySeconds(attempt: attempt), clock: clock)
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
            (item.id, Task { try await poll(id: item.id, provider: item.provider) })
        }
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
}
