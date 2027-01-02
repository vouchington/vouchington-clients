import Foundation
import StoreKit
import VouchaCore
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
                let period = product.subscription?.subscriptionPeriod
                return subscription(
                    type: product.type, period: (period?.unit, period?.value),
                    id: product.id, displayPrice: product.displayPrice,
                    price: (product.price, product.priceFormatStyle.currencyCode)
                )
            }
        }

        static func subscription(
            type: Product.ProductType, period: (unit: Product.SubscriptionPeriod.Unit?, value: Int?),
            id: String, displayPrice: String, price: (amount: Decimal, currency: String)
        ) -> Price? {
            guard type == .autoRenewable, period.value == 1 else { return nil }
            let interval: String
            switch period.unit {
            case .month: interval = "monthly"
            case .year: interval = "yearly"
            default: return nil
            }
            return Price(
                id: id,
                interval: interval,
                displayPrice: displayPrice,
                amount: price.amount,
                currency: price.currency
            )
        }
    }

    let id = UUID()
    var products: [MembershipCatalogProduct] = []
    var resolved: [(plan: String, product: Price)] = []

    func quotes(
        application: String?,
        lookup: @Sendable ([String]) async throws -> [Price]
    ) async -> [(plan: String, product: Price)] {
        guard let application, let app = AppleMembershipApplication(rawValue: application) else { return [] }
        typealias Row = (product: MembershipCatalogProduct, storeProductId: String)
        let rows = products.flatMap { product in
            product.providers.compactMap { provider -> Row? in
                guard app.matches(provider) else { return nil }
                return (product, provider.productId)
            }
        }
        let unique = rows.filter { row in
            ["plus", "pro"].contains(row.product.plan) && !row.storeProductId.isEmpty &&
                rows.count { $0.storeProductId == row.storeProductId } == 1 &&
                rows.count { $0.product.id == row.product.id } == 1
        }
        guard !unique.isEmpty else { return [] }
        let prices: [Price]
        do {
            prices = try await lookup(unique.map(\.storeProductId))
        } catch {
            if !Task.isCancelled, !(error is CancellationError) {
                VouchaLogger(category: "AppleMembershipPrices").error("StoreKit price lookup failed")
            }
            return []
        }
        guard Set(prices.map(\.currency)).count == 1 else { return [] }

        return unique.compactMap { row -> (plan: String, product: Price)? in
            let matches = prices.filter { $0.id == row.storeProductId }
            let catalog = products.filter { $0.id == row.product.id }
            guard matches.count == 1, let price = matches.first,
                  catalog.count == 1, catalog.first?.interval == price.interval else { return nil }
            return (row.product.plan, price)
        }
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
