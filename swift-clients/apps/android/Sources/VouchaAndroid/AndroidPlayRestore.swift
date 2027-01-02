import Foundation
#if os(Android)
    import SkipFuse
#endif
import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

struct AndroidPlayCatalog: Equatable {
    struct Plan: Encodable, Equatable {
        let application: String
        let environment: String
        let product: String
        let basePlan: String
    }

    let plans: [Plan]

    init?(_ products: [MembershipCatalogProduct]) {
        let providers = products.flatMap(\.providers).filter {
            $0.provider == "google_play" && $0.applicationId == NativeMembershipCatalog.androidApplication
        }
        guard !providers.isEmpty else { return nil }
        var rows: [Plan] = []
        for provider in providers {
            guard provider.environment == "test", !provider.productId.isEmpty,
                  let base = provider.basePlanId, !base.isEmpty else { return nil }
            rows.append(Plan(
                application: provider.applicationId, environment: provider.environment,
                product: provider.productId, basePlan: base
            ))
        }
        plans = rows
    }

    static func load(_ client: APIClient, epoch: UInt64) async throws -> Self? {
        let response: MembershipPlansResponse = try await client.send(.membershipPlans, expectedSessionEpoch: epoch)
        return Self(response.products)
    }
}

enum AndroidPlayRestore {
    struct Row: Decodable {
        enum Status: String, Decodable {
            case pending = "PENDING", finishing = "FINISHING", purchased = "PURCHASED"
        }

        let token: String
        let status: Status
    }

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
        for row in rows {
            try transport.checkSession()
            do {
                _ = try await session.submitPlayObservation(token: row.token, pending: row.status == .pending)
            } catch {
                try transport.checkSession()
                failed = true
            }
        }
        if failed { return .nativeMembershipRestoreFailed }
        return rows.isEmpty ? .nativeMembershipRestoreEmpty : .nativeMembershipRestoreSubmitted
    }

    private static func query(_ catalog: AndroidPlayCatalog) async throws -> [Row] {
        #if os(Android)
            let id = UUID().uuidString
            let input = try String(decoding: JSONEncoder().encode(catalog.plans), as: UTF8.self)
            let _: Void = try D.voucha.android.PlayRestoreBridge.INSTANCE().prepare(id)
            defer { let _: Void? = try? D.voucha.android.PlayRestoreBridge.INSTANCE().finish(id) }
            return try await withTaskCancellationHandler {
                try Task.checkCancellation()
                return try await Task.detached {
                    let response: String = try D.voucha.android.PlayRestoreBridge.INSTANCE().query(id, input) ?? ""
                    return try JSONDecoder().decode([Row].self, from: Data(response.utf8))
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
