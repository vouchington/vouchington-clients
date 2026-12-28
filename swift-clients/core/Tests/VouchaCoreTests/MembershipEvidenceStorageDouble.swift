import Foundation
import VouchaCore

final class MembershipEvidenceStorageDouble: MembershipEvidenceStorage, @unchecked Sendable {
    private let lock = NSLock()
    private var data: [String: Data] = [:]
    private var failWrites = false

    func refuseWrites() {
        lock.withLock { failWrites = true }
    }

    func readEvidence(scope: String) -> Data? {
        lock.withLock { data[scope] }
    }

    func writeEvidence(_ value: Data?, scope: String) throws {
        try lock.withLock {
            if failWrites { throw CocoaError(.fileWriteUnknown) }
            data[scope] = value
        }
    }
}
