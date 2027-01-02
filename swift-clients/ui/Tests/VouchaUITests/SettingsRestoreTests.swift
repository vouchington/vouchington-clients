import Foundation
import ViewInspector
import VouchaCore
@testable import VouchaFeatures
import VouchaLocalization
import VouchaTestSupport
import XCTest

@MainActor
final class SettingsRestoreTests: NativeRouteSurfaceViewModelTestCase, CompleteSettingsResponseSeeding {
    private func settings() async throws -> SettingsViewModel {
        seedSettingsResponses()
        let path = "api-fixtures/v1/responses/native.memberships.plans.default.json"
        let root = try ContractRoot.url(requiredPaths: [path])
        CannedFeedURLProtocol.handlers["/api/v1/memberships/plans"] = try (
            Data(contentsOf: ContractRoot.requiredURL(path, root: root)), 200
        )
        let model = try SettingsViewModel(client: makeClient())
        await model.load()
        return model
    }

    func testSubmittingAndEmptyResultsUseTheRefreshedMembershipOnly() async throws {
        let model = try await settings()
        let original = try XCTUnwrap(model.membershipOverview)
        let action = MembershipRestore { client, account, epoch, products, progress in
            XCTAssertEqual(epoch, client.sessionEpoch)
            XCTAssertEqual(account, model.identity?.id)
            XCTAssertFalse(products.isEmpty)
            model.membershipOverview = nil
            progress(original)
            XCTAssertNotNil(model.membershipOverview)
            XCTAssertTrue(model.restoreInFlight)
            await model.restoreMembership(MembershipRestore { _, _, _, _, _ in
                XCTFail("Duplicate restore")
                return (.empty, original)
            })
            return (.submitted, original)
        }
        let button = MembershipRestoreButton(model: model, action: action)
        XCTAssertNoThrow(try button.inspect().find(button: "Restore purchases"))
        try await verify(model, action, "Purchases submitted for verification.")
        XCTAssertEqual(model.membership?.plan, original.membership?.plan)
        try await verify(model, MembershipRestore { _, _, _, _, _ in (.empty, original) }, "No purchases found.")
        try await verify(
            model,
            MembershipRestore { _, _, _, _, _ in (.incomplete(.rejected), original) },
            "Couldn’t restore purchases. Try again."
        )
    }

    func testProductionAndMissingAppleMappingsDoNotOfferSandboxRestore() async throws {
        let model = try await settings()
        XCTAssertTrue(model.canRestoreMembership)
        let path = "api-fixtures/v1/responses/native.memberships.plans.default.json"
        let root = try ContractRoot.url(requiredPaths: [path])
        let data = try Data(contentsOf: ContractRoot.requiredURL(path, root: root))
        let production = String(decoding: data, as: UTF8.self)
            .replacingOccurrences(of: #""test""#, with: #""production""#)
        CannedFeedURLProtocol.handlers["/api/v1/memberships/plans"] = (Data(production.utf8), 200)
        let testProducts = model.applePrices.products
        let originalPrices = model.applePrices.id
        await model.restoreMembership(MembershipRestore { _, _, _, _, _ in
            XCTFail("StoreKit must not open when the catalog changed to production")
            throw CancellationError()
        })
        XCTAssertFalse(model.canRestoreMembership)
        XCTAssertFalse(model.restoreInFlight)
        XCTAssertNotEqual(model.applePrices.id, originalPrices)
        let refreshed = try XCTUnwrap(model.membershipCatalog)
        XCTAssertEqual(refreshed.products.first?.providers.first?.environment, "production")
        await model.loadApplePrices(application: "ai.voucha.ios") { ids in
            XCTAssertEqual(ids, ["voucha.plus.monthly"])
            return [.init(
                id: "voucha.plus.monthly",
                interval: "monthly",
                displayPrice: "$7",
                amount: 7,
                currency: "USD"
            )]
        }
        XCTAssertEqual(model.membershipPlanPresentations[1].priceOptions.map(\.priceText), ["$7"])
        await model.load()
        XCTAssertFalse(model.canRestoreMembership)
        model.applePrices.products += testProducts
        XCTAssertFalse(model.canRestoreMembership)
        model.applePrices.products = []
        XCTAssertFalse(model.canRestoreMembership)
    }

    func testMissingAndMixedReplacementCatalogsNeverOpenStoreKit() async throws {
        for environments in [[], ["test", "production"]] {
            let model = try await settings()
            let products = environments.enumerated().map { index, environment in
                """
                {"id":"plus-\(index)","plan":"plus","interval":"monthly","providers":[
                  {"provider":"apple_app_store","environment":"\(environment)","application_id":"ai.voucha.ios",
                   "product_id":"plus.\(index)","price":null,"base_plan_id":null,"offer_id":null,"sku_id":null}
                ]}
                """
            }
            let json = #"{"products":[\#(products.joined(separator: ","))]}"#
            CannedFeedURLProtocol.handlers["/api/v1/memberships/plans"] = (Data(json.utf8), 200)
            await model.restoreMembership(MembershipRestore { _, _, _, _, _ in
                XCTFail("Invalid mappings must stop before StoreKit")
                throw CancellationError()
            })
            XCTAssertFalse(model.canRestoreMembership)
            XCTAssertEqual(model.membershipCatalog?.products.count, environments.count)
            XCTAssertEqual(model.applePrices.products.flatMap(\.providers).map(\.environment), environments)
        }
    }

    func testLateRecheckCannotReplacePricesAfterAccountChange() async throws {
        let model = try await settings()
        let client = try XCTUnwrap(model.client)
        let path = "/api/v1/memberships/plans"
        let barrier = CannedFeedURLProtocol.requestBarrier(path: path, method: "GET")
        CannedFeedURLProtocol.handlers[path] = (Data(#"{"products":[]}"#.utf8), 200)
        CannedFeedURLProtocol.suspendResponse(path: path)
        defer { CannedFeedURLProtocol.discardPendingResponses() }
        let restore = Task {
            await model.restoreMembership(MembershipRestore { _, _, _, _, _ in
                XCTFail("Account changed before the recheck returned")
                throw CancellationError()
            })
        }
        _ = try await barrier.wait()
        _ = client.fenceSessionRequests()
        let prices = model.applePrices.id
        CannedFeedURLProtocol.releaseResponse(path: path)
        await restore.value
        XCTAssertEqual(model.applePrices.id, prices)
        XCTAssertFalse(try XCTUnwrap(model.membershipCatalog).products.isEmpty)
        XCTAssertNil(model.statusMessage)
    }

    func testFailuresUseLocalizedCategoriesWithoutServerOrProviderText() async throws {
        let model = try await settings()
        let original = try XCTUnwrap(model.membershipOverview)
        try await verify(model, MembershipRestore { _, _, _, _, _ in
            throw VouchaError.apiMessage(statusCode: 429, preconditionCode: "private", message: "raw receipt")
        }, "Too many requests. Please try again later.")
        try await verify(model, MembershipRestore { _, _, _, _, _ in
            (.incomplete(.unavailable), original)
        }, "Service temporarily unavailable. Please try again later.")
        try await verify(model, MembershipRestore { _, _, _, _, _ in
            throw VouchaError.unexpected("private account")
        }, "Couldn’t restore purchases. Try again.")
        await model.restoreMembership(MembershipRestore { _, _, _, _, _ in throw VouchaError.cancelled })
        XCTAssertNil(model.statusMessage)
    }

    func testLeavingSettingsCancelsRestoreAndDropsLateProgress() async throws {
        let model = try await settings()
        let overview = try XCTUnwrap(model.membershipOverview)
        let started = AsyncStream<Void>.makeStream()
        let pending = AsyncStream<Void>.makeStream()
        defer { pending.continuation.finish() }
        let action = MembershipRestore { _, _, _, _, progress in
            started.continuation.finish()
            for await _ in pending.stream {}
            XCTAssertTrue(Task.isCancelled)
            progress(overview)
            return (.submitted, overview)
        }
        let button = MembershipRestoreButton(model: model, action: action)
        try button.inspect().find(button: "Restore purchases").tap()
        let task = try XCTUnwrap(model.restoreTask)
        for await _ in started.stream {}
        XCTAssertTrue(model.restoreInFlight)
        model.membershipOverview = nil
        try SettingsSurface(viewModel: model).inspect().find(ViewType.ScrollView.self).callOnDisappear()
        XCTAssertTrue(task.isCancelled)
        pending.continuation.finish()
        await task.value
        XCTAssertNil(model.restoreTask)
        XCTAssertFalse(model.restoreInFlight)
        XCTAssertNil(model.membershipOverview)
        XCTAssertNil(model.statusMessage)
    }

    func testCancellationFailureAndSupersededRefresh() async throws {
        let model = try await settings()
        let original = try XCTUnwrap(model.membershipOverview)
        try await verify(
            model,
            MembershipRestore { _, _, _, _, _ in throw URLError(.cannotConnectToHost) },
            "Unable to connect. Please try again."
        )
        await model.restoreMembership(MembershipRestore { _, _, _, _, _ in throw CancellationError() })
        XCTAssertNil(model.statusMessage)
        await model.restoreMembership(MembershipRestore { _, _, _, _, progress in
            await model.load()
            model.membershipOverview = nil
            progress(original)
            XCTAssertNil(model.membershipOverview)
            return (.submitted, original)
        })
        XCTAssertNil(model.statusMessage)
        XCTAssertFalse(model.restoreInFlight)
        model.noteMembershipOverviewStale()
        XCTAssertFalse(model.canRestoreMembership)
    }

    private func verify(_ model: SettingsViewModel, _ action: MembershipRestore, _ text: String) async throws {
        await model.restoreMembership(action)
        XCTAssertFalse(model.restoreInFlight)
        let message = try XCTUnwrap(model.statusMessage)
        XCTAssertEqual(UiMessages.string(message, locale: Locale(identifier: "en")), text)
    }
}
