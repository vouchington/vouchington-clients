import Foundation
import StoreKit
import VouchaAPI
import VouchaCore
import VouchaFeatures
import VouchaModels

enum AppleMembershipRestore {
    static let action = MembershipRestore { client, account, epoch, products in
        let transport = try await MembershipAPITransport(client: client, accountId: account, expectedEpoch: epoch)
        let session = MembershipPurchaseSession(
            transport: transport,
            store: RestoreOnlyStore(),
            outbox: MembershipEvidenceOutbox(storage: KeychainMembershipEvidenceStorage(accessGroup: nil)),
            keys: RestoreKeys(),
            clock: RestoreClock()
        )
        let recovery = AppleMembershipRecovery(session: session, products: products)
        let submissions: [AppleMembershipRecovery.Submission]
        do {
            submissions = try await recovery.restore()
        } catch StoreKitError.userCancelled {
            throw CancellationError()
        }
        let failed = submissions.contains { item in
            if case .failure = item { return true }
            return false
        }
        let refreshed = try await transport.membership()
        try transport.checkSession()
        if failed { return (.incomplete, refreshed) }
        return (submissions.isEmpty ? .empty : .submitted, refreshed)
    }
}

private struct RestoreOnlyStore: MembershipStoreAdapter {
    func purchase(launch _: DecodedJSONValue) async throws -> MembershipStorePurchase {
        throw MembershipPurchaseError.storeUnavailableBeforePayment
    }
}

private struct RestoreKeys: MembershipIdempotencyKeys {
    func next() -> String {
        UUID().uuidString.lowercased()
    }
}

private struct RestoreClock: MembershipPurchaseClock {
    func sleep(seconds: TimeInterval) async throws {
        try await Task.sleep(for: .seconds(seconds))
    }
}
