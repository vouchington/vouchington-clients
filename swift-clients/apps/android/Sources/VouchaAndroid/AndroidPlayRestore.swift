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
        _ client: APIClient, _ userID: String, _ epoch: UInt64, _ expected: AndroidPlayCatalog,
        _ refresh: @MainActor () async -> Void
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
        let complete = try await observe(accepted, refresh: refresh) { result in
            try await session.finishPlayObservation(result).status == "verified"
        }
        try transport.checkSession()
        if failed || !complete { return .nativeMembershipRestoreFailed }
        return rows.isEmpty ? .nativeMembershipRestoreEmpty : .nativeMembershipRestoreSubmitted
    }

    /// An unsettled purchase must not hide a verified entitlement from another token.
    static func observe(
        _ accepted: [MembershipVerificationSubmissionResult],
        refresh: @MainActor () async -> Void,
        verify: @escaping @Sendable (MembershipVerificationSubmissionResult) async throws -> Bool
    ) async throws -> Bool {
        try await withThrowingTaskGroup(of: Bool.self) { group in
            for result in accepted {
                group.addTask {
                    do {
                        return try await verify(result)
                    } catch is CancellationError {
                        throw CancellationError()
                    } catch {
                        return false
                    }
                }
            }
            var success = true
            for try await verified in group {
                try Task.checkCancellation()
                if !verified { success = false }
                if verified, !group.isEmpty { await refresh() }
            }
            return success
        }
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
