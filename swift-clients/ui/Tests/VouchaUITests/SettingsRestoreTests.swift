import Foundation
import ViewInspector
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
            MembershipRestore { _, _, _, _, _ in (.incomplete, original) },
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
        await model.restoreMembership(MembershipRestore { _, _, _, _, _ in
            XCTFail("StoreKit must not open when the catalog changed to production")
            throw CancellationError()
        })
        XCTAssertFalse(model.canRestoreMembership)
        XCTAssertFalse(model.restoreInFlight)
        await model.load()
        XCTAssertFalse(model.canRestoreMembership)
        model.applePrices.products += testProducts
        XCTAssertFalse(model.canRestoreMembership)
        model.applePrices.products = []
        XCTAssertFalse(model.canRestoreMembership)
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
            "Couldn’t restore purchases. Try again."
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
