import Foundation
import ViewInspector
@testable import VouchaFeatures
import VouchaTestSupport
import XCTest

extension SettingsMembershipPriceTests: CompleteSettingsResponseSeeding {}

@MainActor
final class SettingsMembershipPriceTests: NativeRouteSurfaceViewModelTestCase {
    private typealias Price = AppleMembershipPrices.Price

    private func loadedSettings() async throws -> SettingsViewModel {
        seedSettingsResponses()
        let path = "api-fixtures/v1/responses/native.memberships.plans.default.json"
        let root = try ContractRoot.url(requiredPaths: [path])
        CannedFeedURLProtocol.handlers["/api/v1/memberships/plans"] = try (
            Data(contentsOf: ContractRoot.requiredURL(path, root: root)),
            200
        )
        let model = try SettingsViewModel(client: makeClient())
        await model.load()
        return model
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
