import Foundation
#if os(Android)
    import SkipFuse
#endif
import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

extension AndroidPlayCatalog {
    static func load(_ client: APIClient, epoch: UInt64) async throws -> Self? {
        let response: MembershipPlansResponse = try await client.send(.membershipPlans, expectedSessionEpoch: epoch)
        return Self(response.products)
    }
}

enum AndroidPlayRestore {
    static func run(
        _ client: APIClient, _ userID: String, _ epoch: UInt64, _ expected: AndroidPlayCatalog
    ) async throws -> UiMessageKey {
        let transport = try await MembershipAPITransport(client: client, accountId: userID, expectedEpoch: epoch)
        guard try await AndroidPlayCatalog.load(client, epoch: epoch) == expected else {
            throw MembershipPurchaseError.unexpectedResponse
        }
        try transport.checkSession()
        let rows = try await query(expected)
        try transport.checkSession()
        let session = MembershipPurchaseSession(
            transport: transport, store: RestoreOnly(), outbox: MembershipEvidenceOutbox(
                storage: AndroidMembershipEvidenceStorage()
            ), keys: Keys(), clock: Clock()
        )
        var failed = false
        var accepted: [MembershipVerificationSubmissionResult] = []
        for row in rows {
            try transport.checkSession()
            do {
                let result = try await session.submitPlayObservation(token: row.token, pending: row.status == .pending)
                accepted.append(result)
            } catch {
                try transport.checkSession()
                failed = true
            }
        }
        // Deliver every token before waiting for a pending purchase to settle.
        for result in accepted {
            try Task.checkCancellation()
            do {
                let status = try await session.finishPlayObservation(result)
                if status.status != "verified" { failed = true }
            } catch {
                try transport.checkSession()
                failed = true
            }
        }
        if failed { return .nativeMembershipRestoreFailed }
        return rows.isEmpty ? .nativeMembershipRestoreEmpty : .nativeMembershipRestoreSubmitted
    }

    private static func query(_ catalog: AndroidPlayCatalog) async throws -> [AndroidPlayCatalog.Row] {
        #if os(Android)
            let id = UUID().uuidString
            let input = try catalog.encodedPlans()
            let _: Void = try D.voucha.android.PlayRestoreBridge.INSTANCE().prepare(id)
            defer { let _: Void? = try? D.voucha.android.PlayRestoreBridge.INSTANCE().finish(id) }
            return try await withTaskCancellationHandler {
                try Task.checkCancellation()
                return try await Task.detached {
                    let response: String = try D.voucha.android.PlayRestoreBridge.INSTANCE().query(id, input) ?? ""
                    return try AndroidPlayCatalog.observations(from: response)
                }.value
            } onCancel: {
                let _: Void? = try? D.voucha.android.PlayRestoreBridge.INSTANCE().finish(id)
            }
        #else
            throw MembershipPurchaseError.storeUnavailableBeforePayment
        #endif
    }

    private struct RestoreOnly: MembershipStoreAdapter {
        func purchase(launch _: DecodedJSONValue) async throws -> MembershipStorePurchase {
            throw MembershipPurchaseError.storeUnavailableBeforePayment
        }
    }

    private struct Keys: MembershipIdempotencyKeys {
        func next() -> String {
            UUID().uuidString.lowercased()
        }
    }

    private struct Clock: MembershipPurchaseClock {
        func sleep(seconds: TimeInterval) async throws {
            try await Task.sleep(for: .seconds(seconds))
        }
    }
}
