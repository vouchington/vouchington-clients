import Foundation

public enum NativeMembershipStore: String, Sendable, Equatable {
    case appleIOS
    case appleMacOS
    case googlePlay
    case microsoftStore
    case macCatalyst
}

public enum MembershipPurchaseRefusal: String, Sendable, Equatable {
    case conflict
    case stripeCheckout
    case noStoreRow
    case playLaunchMismatch
    case replacementUnavailable
}

public struct NativeMembershipStoreRow: Equatable, Sendable {
    public let canonicalProductId: String
    public let plan: String
    public let provider: String
    public let applicationId: String
    public let storeProductId: String
    public let basePlanId: String?
    public let skuId: String?
}

public enum AppleMembershipApplication: String, Sendable {
    case ios = "ai.voucha.ios"
    case macOS = "ai.voucha.macos"

    public func matches(_ mapping: MembershipCatalogProvider) -> Bool {
        mapping.provider == "apple_app_store" && mapping.applicationId == rawValue
    }
}

public enum NativeMembershipCatalog {
    public static let androidApplication = "ai.voucha.android"

    public static func rows(
        in products: [MembershipCatalogProduct],
        for store: NativeMembershipStore
    ) -> [NativeMembershipStoreRow] {
        products.flatMap { product in
            product.providers.compactMap { provider in
                guard matches(provider, store: store) else { return nil }
                return NativeMembershipStoreRow(
                    canonicalProductId: product.id,
                    plan: product.plan,
                    provider: provider.provider,
                    applicationId: provider.applicationId,
                    storeProductId: provider.productId,
                    basePlanId: provider.basePlanId,
                    skuId: provider.skuId
                )
            }
        }
    }

    public static func admissionRefusal(
        provider: String,
        productId: String,
        store: NativeMembershipStore,
        products: [MembershipCatalogProduct],
        overview: NativeMembershipOverview
    ) -> MembershipPurchaseRefusal? {
        if provider == "stripe" {
            return .stripeCheckout
        }
        if !surfaceAccepts(provider, store: store) {
            return .noStoreRow
        }
        if overview.blocksStoreReplacement {
            return .replacementUnavailable
        }
        let matched = rows(in: products, for: store).filter { $0.canonicalProductId == productId }
        guard matched.count == 1 else {
            return .noStoreRow
        }
        return nil
    }

    public static func refusal(
        for intent: NativeMembershipPurchaseIntent,
        products: [MembershipCatalogProduct],
        store: NativeMembershipStore,
        overview: NativeMembershipOverview
    ) -> MembershipPurchaseRefusal? {
        if let refusal = admissionRefusal(
            provider: intent.provider,
            productId: intent.productId,
            store: store,
            products: products,
            overview: overview
        ) {
            return refusal
        }
        let launch = intent.launch
        let kind = membershipLaunchString(launch, "kind")
        if kind == "stripe_checkout" { return .stripeCheckout }
        guard kind == intent.provider else { return .noStoreRow }
        let row = rows(in: products, for: store).first { $0.canonicalProductId == intent.productId }
        if store == .googlePlay, let row, !playLaunchMatches(row, launch) {
            return .playLaunchMismatch
        }
        if store == .appleIOS, let row, membershipLaunchString(launch, "product_id") != row.storeProductId {
            return .noStoreRow
        }
        return nil
    }

    private static func matches(
        _ provider: MembershipCatalogProvider,
        store: NativeMembershipStore
    ) -> Bool {
        switch store {
        case .appleIOS:
            AppleMembershipApplication.ios.matches(provider)
        case .appleMacOS:
            AppleMembershipApplication.macOS.matches(provider)
        case .googlePlay:
            provider.provider == "google_play" && provider.applicationId == androidApplication
        case .microsoftStore:
            provider.provider == "microsoft_store"
        case .macCatalyst:
            false
        }
    }

    private static func surfaceAccepts(_ provider: String, store: NativeMembershipStore) -> Bool {
        switch store {
        case .appleIOS, .appleMacOS:
            provider == "apple_app_store"
        case .googlePlay:
            provider == "google_play"
        case .microsoftStore:
            provider == "microsoft_store"
        case .macCatalyst:
            false
        }
    }

    private static func playLaunchMatches(
        _ row: NativeMembershipStoreRow,
        _ launch: DecodedJSONValue
    ) -> Bool {
        membershipLaunchString(launch, "product_id") == row.storeProductId &&
            membershipLaunchString(launch, "base_plan_id") == row.basePlanId
    }
}

private func membershipLaunchString(_ launch: DecodedJSONValue, _ key: String) -> String? {
    guard case let .object(object) = launch, case let .string(value) = object[key] else {
        return nil
    }
    return value
}
