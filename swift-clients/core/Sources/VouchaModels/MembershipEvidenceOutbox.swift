import Foundation
import VouchaCore

/// Serializes updates across sessions that share a platform credential store.
public struct MembershipEvidenceOutbox: Sendable {
    private struct Record: Codable {
        let transaction: String
        let submission: NativeMembershipVerificationSubmission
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
        _ submission: NativeMembershipVerificationSubmission,
        transaction: String,
        scope: String
    ) throws -> NativeMembershipVerificationSubmission {
        try Self.lock.withLock {
            var queue = try records(scope)
            if let match = queue.first(where: {
                $0.submission.provider == submission.provider && $0.transaction == transaction
            }) {
                guard try canonical(match.submission.evidence) == canonical(submission.evidence)
                else { throw MembershipPurchaseError.conflictingEvidence }
                // A duplicate store observation reuses the entire original request.
                return match.submission
            }
            guard !transaction.isEmpty, !submission.idempotencyKey.isEmpty,
                  !queue.contains(where: { $0.submission.idempotencyKey == submission.idempotencyKey })
            else { throw MembershipPurchaseError.conflictingEvidence }
            queue.append(Record(transaction: transaction, submission: submission))
            try storage.writeEvidence(JSONEncoder().encode(queue), scope: scope)
            return submission
        }
    }

    func remove(_ submission: NativeMembershipVerificationSubmission, scope: String) throws {
        try Self.lock.withLock {
            var queue = try records(scope)
            guard let index = queue.firstIndex(where: { $0.submission.idempotencyKey == submission.idempotencyKey })
            else { return }
            let current = queue[index].submission
            guard current.provider == submission.provider, current.purchaseIntentId == submission.purchaseIntentId,
                  try canonical(current.evidence) == canonical(submission.evidence)
            else { throw MembershipPurchaseError.conflictingEvidence }
            queue.remove(at: index)
            try storage.writeEvidence(queue.isEmpty ? nil : JSONEncoder().encode(queue), scope: scope)
        }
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
