import Foundation
import VouchaCore

/// Uses the existing encrypted preference bridge and its synchronous commit acknowledgement.
struct AndroidMembershipEvidenceStorage: MembershipEvidenceStorage {
    private let store = AndroidCheckedCookieSecretStore()

    func readEvidence(scope: String) throws -> Data? {
        guard let encoded = try store.string(forKey: key(scope)) else { return nil }
        guard let bytes = Data(base64Encoded: encoded) else { throw CocoaError(.fileReadCorruptFile) }
        return bytes
    }

    func writeEvidence(_ data: Data?, scope: String) throws {
        if let data {
            try store.set(data.base64EncodedString(), forKey: key(scope))
        } else {
            try store.removeValue(forKey: key(scope))
        }
    }

    private func key(_ scope: String) -> String {
        "ai.voucha.membership-evidence-v1.\(scope)"
    }
}
