import Foundation
import StoreKit
import VouchaModels

struct AppleMembershipPrices {
    struct Price {
        let id: String
        let interval: String
        let displayPrice: String
        let amount: Decimal
        let currency: String

        static func lookup(_ ids: [String]) async throws -> [Price] {
            try await Product.products(for: ids).compactMap { product in
                guard product.type == .autoRenewable,
                      let period = product.subscription?.subscriptionPeriod,
                      period.value == 1 else { return nil }
                let interval: String
                switch period.unit {
                case .month: interval = "monthly"
                case .year: interval = "yearly"
                default: return nil
                }
                return Price(
                    id: product.id,
                    interval: interval,
                    displayPrice: product.displayPrice,
                    amount: product.price,
                    currency: product.priceFormatStyle.currencyCode
                )
            }
        }
    }

    let id = UUID()
    var products: [MembershipCatalogProduct] = []
    var resolved: [(plan: String, product: Price)] = []

    func quotes(
        application: String?,
        lookup: @Sendable ([String]) async throws -> [Price]
    ) async -> [(plan: String, product: Price)] {
        let store: NativeMembershipStore
        switch application {
        case NativeMembershipCatalog.appleIOSApplication: store = .appleIOS
        case NativeMembershipCatalog.appleMacOSApplication: store = .appleMacOS
        default: return []
        }
        let rows = NativeMembershipCatalog.rows(in: products, for: store)
        let unique = rows.filter { row in
            ["plus", "pro"].contains(row.plan) && !row.storeProductId.isEmpty &&
                rows.count { $0.storeProductId == row.storeProductId } == 1 &&
                rows.count { $0.canonicalProductId == row.canonicalProductId } == 1
        }
        guard !unique.isEmpty, let prices = try? await lookup(unique.map(\.storeProductId)),
              Set(prices.map(\.currency)).count == 1 else { return [] }

        return unique.compactMap { row -> (plan: String, product: Price)? in
            let matches = prices.filter { $0.id == row.storeProductId }
            let catalog = products.filter { $0.id == row.canonicalProductId }
            guard matches.count == 1, let price = matches.first,
                  catalog.count == 1, catalog.first?.interval == price.interval else { return nil }
            return (row.plan, price)
        }.sorted { $0.product.amount < $1.product.amount }
    }
}

extension SettingsViewModel {
    func loadApplePrices(
        application: String? = Bundle.main.bundleIdentifier,
        lookup: @Sendable ([String]) async throws -> [AppleMembershipPrices.Price] = {
            try await AppleMembershipPrices.Price.lookup($0)
        }
    ) async {
        let snapshot = applePrices
        let quotes = await snapshot.quotes(application: application, lookup: lookup)
        guard !Task.isCancelled, applePrices.id == snapshot.id else { return }
        applePrices.resolved = quotes
    }
}
