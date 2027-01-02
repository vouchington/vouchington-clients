import Crypto
import Foundation

/// Each entry belongs to one authenticated account at one API origin.
/// Implementations must use protected storage and report failed durable writes.
public protocol MembershipEvidenceStorage: Sendable {
    func readEvidence(scope: String) throws -> Data?
    func writeEvidence(_ data: Data?, scope: String) throws
}

#if canImport(Security)
    public struct KeychainMembershipEvidenceStorage: MembershipEvidenceStorage {
        private let accessGroup: String?

        public init(accessGroup: String?) {
            self.accessGroup = accessGroup
        }

        public func readEvidence(scope: String) throws -> Data? {
            try item(scope).read()
        }

        public func writeEvidence(_ data: Data?, scope: String) throws {
            let record = item(scope)
            if let data {
                guard record.write(data) else { throw NativeOAuthSecureStateError.unavailable }
            } else {
                try record.delete()
            }
        }

        private func item(_ scope: String) -> KeychainNativePendingState {
            KeychainNativePendingState(
                service: "ai.voucha.membership-evidence-v1", account: scope,
                accessGroup: accessGroup, useDataProtection: true
            )
        }
    }
#endif

/// Only a digest of the signed evidence belongs in the replay index.
package func membershipEvidenceDigest(_ data: Data) -> Data {
    Data(SHA256.hash(data: data))
}
