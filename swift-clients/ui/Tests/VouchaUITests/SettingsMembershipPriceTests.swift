import Foundation
import StoreKit
import ViewInspector
@testable import VouchaFeatures
import VouchaTestSupport
import XCTest

extension SettingsMembershipPriceTests: CompleteSettingsResponseSeeding {}

@MainActor
final class SettingsMembershipPriceTests: NativeRouteSurfaceViewModelTestCase {
    private typealias Price = AppleMembershipPrices.Price

    private func loadedSettings(plans: Data? = nil) async throws -> SettingsViewModel {
        seedSettingsResponses()
        let path = "api-fixtures/v1/responses/native.memberships.plans.default.json"
        let root = try ContractRoot.url(requiredPaths: [path])
        CannedFeedURLProtocol.handlers["/api/v1/memberships/plans"] = try (
            plans ?? Data(contentsOf: ContractRoot.requiredURL(path, root: root)),
            200
        )
        let model = try SettingsViewModel(client: makeClient())
        await model.load()
        return model
    }

    func testMacAndPhoneProductsForTheSamePlanUseSeparatePriceLookups() async throws {
        let plans = """
        {"products":[{"id":"plus","plan":"plus","interval":"monthly","providers":[
          {"provider":"apple_app_store","environment":"test","application_id":"ai.voucha.ios",
           "product_id":"phone.plus","price":null,"base_plan_id":null,"offer_id":null,"sku_id":null},
          {"provider":"apple_app_store","environment":"test","application_id":"ai.voucha.macos",
           "product_id":"mac.plus","price":null,"base_plan_id":null,"offer_id":null,"sku_id":null}
        ]}]}
        """
        let model = try await loadedSettings(plans: Data(plans.utf8))
        await model.loadApplePrices(application: "ai.voucha.macos") { ids in
            XCTAssertEqual(ids, ["mac.plus"])
            return [Price(id: "mac.plus", interval: "monthly", displayPrice: "$9", amount: 9, currency: "USD")]
        }
        XCTAssertEqual(model.membershipPlanPresentations[1].priceOptions.map(\.priceText), ["$9"])
        await model.loadApplePrices(application: "ai.voucha.ios") { ids in
            XCTAssertEqual(ids, ["phone.plus"])
            return [Price(id: "phone.plus", interval: "monthly", displayPrice: "$7", amount: 7, currency: "USD")]
        }
        XCTAssertEqual(model.membershipPlanPresentations[1].priceOptions.map(\.priceText), ["$7"])
        await model.loadApplePrices(application: nil)
        XCTAssertTrue(model.membershipPlanPresentations[1].priceOptions.isEmpty)
    }

    func testUnrecognizedApplicationCannotRequestPricesEvenWhenMapped() async throws {
        let plans = """
        {"products":[{"id":"plus","plan":"plus","interval":"monthly","providers":[
          {"provider":"apple_app_store","environment":"test","application_id":"other.application",
           "product_id":"test.plus","price":null,"base_plan_id":null,"offer_id":null,"sku_id":null}
        ]}]}
        """
        let model = try await loadedSettings(plans: Data(plans.utf8))
        await model.loadApplePrices(application: "other.application") { _ in
            XCTFail("Unsupported applications must not request StoreKit products")
            return []
        }
        XCTAssertTrue(model.membershipPlanPresentations[1].priceOptions.isEmpty)
    }

    func testOnlySingleMonthOrYearAutoRenewableStorePricesAreEligible() throws {
        func quote(
            _ unit: Product.SubscriptionPeriod.Unit?,
            value: Int = 1,
            type: Product.ProductType = .autoRenewable
        ) -> Price? {
            Price.subscription(
                type: type, period: (unit, value), id: "plus",
                displayPrice: "12,50 €", price: (12.5, "EUR")
            )
        }

        XCTAssertEqual(quote(.month)?.interval, "monthly")
        let annual = try XCTUnwrap(quote(.year))
        XCTAssertEqual(annual.interval, "yearly")
        XCTAssertEqual(annual.displayPrice, "12,50 €")
        XCTAssertEqual(annual.amount, 12.5)
        XCTAssertEqual(annual.currency, "EUR")
        XCTAssertNil(quote(.week))
        XCTAssertNil(quote(nil))
        XCTAssertNil(quote(.month, value: 3))
        XCTAssertNil(quote(.month, type: .nonRenewable))
    }

    func testStartingPriceUsesTheLowestStoreAmountForTheSamePlan() async throws {
        let model = try await loadedSettings()
        let monthly = Price(id: "month", interval: "monthly", displayPrice: "$8", amount: 8, currency: "USD")
        let annual = Price(id: "year", interval: "yearly", displayPrice: "$80", amount: 80, currency: "USD")
        model.applePrices.resolved = [("plus", annual), ("plus", monthly)]
        let plan = model.membershipPlanPresentations[1]
        XCTAssertTrue(plan.priceSummaryText.contains("$8"))
        XCTAssertFalse(plan.priceSummaryText.contains("$80"))
        XCTAssertEqual(plan.priceOptions.map(\.intervalText), ["Monthly", "Yearly"])
    }

    func testStorePriceIsRenderedVerbatimOnlyForMatchedPlanAndPeriod() async throws {
        let model = try await loadedSettings()
        XCTAssertTrue(model.membershipPlanPresentations[1].priceOptions.isEmpty)
        await model.loadApplePrices(application: "ai.voucha.ios") { ids in
            XCTAssertTrue(ids.contains("voucha.plus.monthly"))
            XCTAssertFalse(ids.contains("price_native_plus_monthly"))
            return [
                Price(
                    id: "voucha.plus.monthly",
                    interval: "monthly",
                    displayPrice: "7,49 €",
                    amount: 7.49,
                    currency: "EUR"
                ),
                Price(id: "unknown", interval: "monthly", displayPrice: "8 €", amount: 8, currency: "EUR")
            ]
        }
        let plans = model.membershipPlanPresentations
        XCTAssertEqual(plans[1].priceOptions.map(\.priceText), ["7,49 €"])
        XCTAssertEqual(plans[1].priceOptions.map(\.intervalText), ["Monthly"])
        XCTAssertEqual(plans[1].priceSummaryText, "Price")
        XCTAssertEqual(plans[2].priceSummaryText, "Price unavailable")
        let section = SettingsSurface(viewModel: model).membershipSection
        XCTAssertNoThrow(try section.inspect().find(text: "7,49 €"))
        model.noteMembershipOverviewStale()
        XCTAssertTrue(model.membershipPlanPresentations[1].priceOptions.isEmpty)
    }

    func testUnavailableStoreAndAmbiguousOrWrongPeriodProductsStayUnpriced() async throws {
        let model = try await loadedSettings()
        let monthly = Price(
            id: "voucha.plus.monthly",
            interval: "monthly",
            displayPrice: "$8",
            amount: 8,
            currency: "USD"
        )
        let yearly = Price(
            id: "voucha.plus.monthly",
            interval: "yearly",
            displayPrice: "$80",
            amount: 80,
            currency: "USD"
        )
        for response in [[monthly, monthly], [yearly], []] {
            await model.loadApplePrices(application: "ai.voucha.ios") { _ in response }
            XCTAssertTrue(model.membershipPlanPresentations[1].priceOptions.isEmpty)
        }
        await model.loadApplePrices(application: "ai.voucha.macos") { ids in
            XCTAssertFalse(ids.contains(monthly.id))
            return [monthly]
        }
        XCTAssertTrue(model.membershipPlanPresentations[1].priceOptions.isEmpty)
        await model.loadApplePrices(application: "ai.voucha.ios") { _ in throw URLError(.notConnectedToInternet) }
        XCTAssertEqual(model.membershipPlanPresentations[1].priceSummaryText, "Price unavailable")
        model.applePrices.products += model.applePrices.products
        await model.loadApplePrices(application: "ai.voucha.ios") { _ in
            XCTFail("Ambiguous product mapping")
            return []
        }
    }

    func testSupersededStoreLookupDoesNotRepopulatePrices() async throws {
        let model = try await loadedSettings()
        await model.loadApplePrices(application: "ai.voucha.ios") { _ in
            await MainActor.run { model.applePrices = AppleMembershipPrices() }
            return [Price(
                id: "voucha.plus.monthly",
                interval: "monthly",
                displayPrice: "$8",
                amount: 8,
                currency: "USD"
            )]
        }
        XCTAssertTrue(model.applePrices.resolved.isEmpty)
    }
}
