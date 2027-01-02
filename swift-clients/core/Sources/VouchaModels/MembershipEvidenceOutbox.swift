import Foundation
import VouchaCore

/// Serializes updates across sessions that share a platform credential store.
public struct MembershipEvidenceOutbox: Sendable {
    private struct Record: Codable {
        let transaction: String
        let submission: NativeMembershipVerificationSubmission
    }

    private struct StoreReplay: Codable {
        let digest: Data
        let key: String
    }

    private static let lock = NSLock()
    private let storage: any MembershipEvidenceStorage

    public init(storage: any MembershipEvidenceStorage) {
        self.storage = storage
    }

    func pending(scope: String) throws -> [NativeMembershipVerificationSubmission] {
        try Self.lock.withLock { try records(scope).map(\.submission) }
    }

    func save(
        _ candidate: NativeMembershipVerificationSubmission,
        transaction: String,
        scope: String
    ) throws -> NativeMembershipVerificationSubmission {
        try Self.lock.withLock {
            let submission = try replayIfAccepted(candidate, transaction: transaction, scope: scope)
            var queue = try records(scope)
            for record in queue where record.transaction == transaction &&
                record.submission.provider == submission.provider {
                let prior = record.submission
                if try canonical(prior.evidence) == canonical(submission.evidence) {
                    return prior
                }
                // A renewal-state change can re-sign the same StoreKit transaction before delivery.
                guard submission.provider == "apple_app_store",
                      prior.purchaseIntentId == submission.purchaseIntentId else {
                    throw MembershipPurchaseError.conflictingEvidence
                }
            }
            guard !transaction.isEmpty, !submission.idempotencyKey.isEmpty,
                  !queue.contains(where: { $0.submission.idempotencyKey == submission.idempotencyKey })
            else { throw MembershipPurchaseError.conflictingEvidence }
            queue.append(Record(transaction: transaction, submission: submission))
            try storage.writeEvidence(JSONEncoder().encode(queue), scope: scope)
            return submission
        }
    }

    func remove(
        _ submission: NativeMembershipVerificationSubmission, scope: String, accepted: Bool = true
    ) throws {
        try Self.lock.withLock {
            var queue = try records(scope)
            guard let index = queue.firstIndex(where: { $0.submission.idempotencyKey == submission.idempotencyKey })
            else { return }
            let current = queue[index].submission
            guard current.provider == submission.provider, current.purchaseIntentId == submission.purchaseIntentId,
                  try canonical(current.evidence) == canonical(submission.evidence)
            else { throw MembershipPurchaseError.conflictingEvidence }
            if accepted, let replayScope = replayScope(current.provider, scope: scope) {
                let digest = try fingerprint(current, transaction: queue[index].transaction)
                var accepted = try replays(replayScope)
                accepted.removeAll { $0.digest == digest }
                accepted.append(StoreReplay(digest: digest, key: current.idempotencyKey))
                // Keep the secure item small. Never evict an unacknowledged payment.
                try storage.writeEvidence(JSONEncoder().encode(accepted.suffix(24)), scope: replayScope)
            }
            queue.remove(at: index)
            try storage.writeEvidence(queue.isEmpty ? nil : JSONEncoder().encode(queue), scope: scope)
        }
    }

    private func replayScope(_ provider: String, scope: String) -> String? {
        switch provider {
        case "apple_app_store": "apple-replay:" + scope
        case "google_play": "play-replay:" + scope
        default: nil
        }
    }

    private func replays(_ scope: String) throws -> [StoreReplay] {
        guard let data = try storage.readEvidence(scope: scope) else { return [] }
        return try JSONDecoder().decode([StoreReplay].self, from: data)
    }

    private func fingerprint(_ body: NativeMembershipVerificationSubmission, transaction: String) throws -> Data {
        let identity = try [transaction, body.purchaseIntentId, canonical(body.evidence).base64EncodedString()]
        return try membershipEvidenceDigest(JSONEncoder().encode(identity))
    }

    private func replayIfAccepted(
        _ body: NativeMembershipVerificationSubmission, transaction: String, scope: String
    ) throws -> NativeMembershipVerificationSubmission {
        guard let replayScope = replayScope(body.provider, scope: scope) else { return body }
        let digest = try fingerprint(body, transaction: transaction)
        guard let match = try replays(replayScope).first(where: { $0.digest == digest }) else { return body }
        return NativeMembershipVerificationSubmission(
            evidence: body.evidence, idempotencyKey: match.key,
            provider: body.provider, purchaseIntentId: body.purchaseIntentId
        )
    }

    private func canonical(_ evidence: DecodedJSONValue) throws -> Data {
        let encoder = JSONEncoder()
        encoder.outputFormatting = .sortedKeys
        return try encoder.encode(evidence)
    }

    private func records(_ scope: String) throws -> [Record] {
        guard !scope.isEmpty else { throw MembershipPurchaseError.conflictingEvidence }
        guard let data = try storage.readEvidence(scope: scope) else { return [] }
        return try JSONDecoder().decode([Record].self, from: data)
    }
}
