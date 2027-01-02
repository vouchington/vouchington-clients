import Foundation
import VouchaCore

// periphery:ignore - AndroidPlayRestore submits and observes purchases outside the macOS index.
public extension MembershipPurchaseSession {
    func finishPlayObservation(
        _ submitted: MembershipVerificationSubmissionResult
    ) async throws -> NativeMembershipVerification {
        try transport.checkSession()
        let item = submitted.verification
        guard item.provider == "google_play" else { throw MembershipPurchaseError.unexpectedResponse }
        if MembershipVerificationPolling.isTerminal(status: item.status, reasonCode: item.reasonCode) {
            return item
        }
        return try await poll(id: item.id, provider: item.provider)
    }

    /// The provider query, never a new intent, supplies evidence for an explicit restore.
    func submitPlayObservation(
        token: String, pending: Bool
    ) async throws -> MembershipVerificationSubmissionResult {
        try transport.checkSession()
        guard !token.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else {
            throw MembershipPurchaseError.unexpectedResponse
        }
        let body = NativeMembershipVerificationSubmission(
            evidence: .object(["purchase_token": .string(token)]),
            idempotencyKey: keys.next(),
            provider: "google_play",
            purchaseIntentId: nil
        )
        // A pending purchase can settle with the same token. Reverify that transition once.
        let identity = (pending ? "pending:" : "purchased:") + membershipEvidenceDigest(Data(token.utf8))
            .base64EncodedString()
        let saved = try outbox.save(body, transaction: identity, scope: transport.evidenceScope)
        return try await deliver(saved)
    }
}
