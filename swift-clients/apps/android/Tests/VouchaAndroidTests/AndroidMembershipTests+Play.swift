import Foundation
#if !canImport(Darwin)
    import FoundationNetworking
#endif
@testable import VouchaAndroid
import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels
import XCTest

extension AndroidMembershipTests {
    @MainActor
    func testPlayFailureAndFailedRefreshKeepThePlanButReportDifferentOutcomes() async throws {
        let test = try playProduct("test")
        for submitted in [false, true] {
            AndroidAuthURLProtocol.resetRequests()
            let client = try makeClient()
            let model = AndroidMembershipModel(
                client: client, userID: "one", epoch: client.sessionEpoch, currentUserID: { "one" }
            )
            AndroidAuthURLProtocol.setIdentity(Data(#"{"membership":null}"#.utf8))
            await model.load()
            await model.loadCatalog { _, _ in AndroidPlayCatalog([test]) }
            AndroidAuthURLProtocol.setIdentity(Data("{}".utf8))
            await model.restore { _, _, _, _, _ in
                guard submitted else { throw URLError(.notConnectedToInternet) }
                return .nativeMembershipRestoreSubmitted
            }
            XCTAssertTrue(model.failed)
            XCTAssertFalse(model.canRestore)
            XCTAssertEqual(model.plan, .nativeSwiftMembershipFree)
            XCTAssertEqual(
                model.feedback,
                submitted ? .nativeMembershipRestoreSubmitted : .nativeMembershipRestoreFailed
            )
            AndroidAuthURLProtocol.setIdentity(Data(#"{"membership":{"plan":"plus","status":"active"}}"#.utf8))
            await model.load()
            await model.loadCatalog { _, _ in AndroidPlayCatalog([test]) }
            XCTAssertEqual(model.plan, .nativeSwiftPresentationValuesPlus)
            XCTAssertFalse(model.failed)
            XCTAssertNil(model.feedback)
            XCTAssertEqual(AndroidAuthURLProtocol.requestSnapshot().count, submitted ? 3 : 2)
            client.fenceSessionRequests()
            XCTAssertNil(model.plan)
        }
    }

    @MainActor
    func testVerifiedPlanAppearsWhileAnotherPlayPurchaseIsPending() async throws {
        let client = try makeClient()
        let model = AndroidMembershipModel(
            client: client, userID: "one", epoch: client.sessionEpoch, currentUserID: { "one" }
        )
        AndroidAuthURLProtocol.setIdentity(Data(#"{"membership":null}"#.utf8))
        await model.load()
        let test = try playProduct("test")
        await model.loadCatalog { _, _ in AndroidPlayCatalog([test]) }
        let results = try ["pending", "settled"].map { id in
            let data = Data("""
            {"verification":{"id":"\(
                id
            )","status":"pending","provider":"google_play","reasonCode":null,"createdAt":"now"}}
            """.utf8)
            return try MembershipVerificationSubmissionResult.created(
                JSONDecoder().decode(NativeMembershipVerificationResponse.self, from: data)
            )
        }
        let (gate, signal) = AsyncStream<Void>.makeStream()
        await model.restore { _, _, _, _, refresh in
            AndroidAuthURLProtocol.setIdentity(Data(#"{"membership":{"plan":"plus","status":"active"}}"#.utf8))
            let success = try await AndroidPlayRestore.observe(results, refresh: {
                await refresh()
                XCTAssertTrue(model.restoring)
                XCTAssertEqual(model.plan, .nativeSwiftPresentationValuesPlus)
                signal.finish()
            }, verify: { result in
                if result.verification.id == "pending" {
                    for await _ in gate {}
                }
                return true
            })
            XCTAssertTrue(success)
            return .nativeMembershipRestoreSubmitted
        }
        XCTAssertEqual(model.plan, .nativeSwiftPresentationValuesPlus)
        XCTAssertEqual(AndroidAuthURLProtocol.requestSnapshot().count, 3)
    }

    @MainActor
    func testCatalogFailurePreservesPlanAndAllowsRetryWithoutQueryingPlay() async throws {
        let client = try makeClient()
        let model = AndroidMembershipModel(
            client: client, userID: "one", epoch: client.sessionEpoch, currentUserID: { "one" }
        )
        AndroidAuthURLProtocol.setIdentity(Data(#"{"membership":null}"#.utf8))
        await model.load()
        await model.loadCatalog { _, _ in throw URLError(.notConnectedToInternet) }
        XCTAssertTrue(model.failed)
        XCTAssertEqual(model.plan, .nativeSwiftMembershipFree)
        XCTAssertFalse(model.canRestore)
        await model.load()
        await model.loadCatalog { _, _ in nil }
        XCTAssertFalse(model.failed)
        XCTAssertFalse(model.canRestore)
        let test = try playProduct("test")
        await model.loadCatalog { _, _ in AndroidPlayCatalog([test]) }
        XCTAssertTrue(model.canRestore)
        XCTAssertEqual(AndroidAuthURLProtocol.requestSnapshot().count, 2)
    }

    @MainActor
    func testOnlyExplicitRestoreForTestProductsRefreshesMembership() async throws {
        let client = try makeClient()
        let model = AndroidMembershipModel(
            client: client, userID: "one", epoch: client.sessionEpoch, currentUserID: { "one" }
        )
        AndroidAuthURLProtocol.setIdentity(Data(#"{"membership":null}"#.utf8))
        await model.load()
        XCTAssertFalse(model.canRestore)
        await model.restore { _, _, _, _, _ in
            XCTFail("A missing catalog must not start Play")
            return .nativeMembershipRestoreEmpty
        }
        let test = try playProduct("test")
        let production = try playProduct("production")
        XCTAssertNil(AndroidPlayCatalog([]))
        XCTAssertNil(AndroidPlayCatalog([production]))
        XCTAssertNil(AndroidPlayCatalog([test, production]))
        await model.loadCatalog { _, _ in AndroidPlayCatalog([test]) }
        XCTAssertTrue(model.canRestore)
        XCTAssertEqual(AndroidAuthURLProtocol.requestSnapshot().count, 1)
        await model.restore { _, user, _, catalog, _ in
            XCTAssertFalse(model.canRestore)
            XCTAssertEqual(user, "one")
            XCTAssertEqual(catalog.plans.first?.product, "voucha.plus.monthly")
            return .nativeMembershipRestoreSubmitted
        }
        XCTAssertEqual(model.feedback, .nativeMembershipRestoreSubmitted)
        XCTAssertEqual(AndroidAuthURLProtocol.requestSnapshot().count, 2)
        await model.restore { _, _, _, _, _ in
            client.fenceSessionRequests()
            return .nativeMembershipRestoreEmpty
        }
        XCTAssertFalse(model.canRestore)
        XCTAssertNil(model.feedback)
        XCTAssertNil(model.overview)
        XCTAssertEqual(AndroidAuthURLProtocol.requestSnapshot().count, 2)
    }

    @MainActor
    func testDuplicateRestoreAndDismissalCannotPublishOrRefreshOldResults() async throws {
        let client = try makeClient()
        let model = AndroidMembershipModel(
            client: client, userID: "one", epoch: client.sessionEpoch, currentUserID: { "one" }
        )
        AndroidAuthURLProtocol.setIdentity(Data(#"{"membership":null}"#.utf8))
        let product = try playProduct("test")
        await model.load()
        await model.loadCatalog { _, _ in AndroidPlayCatalog([product]) }
        await model.restore { _, _, _, _, _ in
            XCTAssertEqual(model.feedback, .nativeMembershipRestoreInProgress)
            await model.restore { _, _, _, _, _ in
                XCTFail("A second tap cannot start another Play request")
                return .nativeMembershipRestoreSubmitted
            }
            model.reset()
            await model.load()
            await model.loadCatalog { _, _ in AndroidPlayCatalog([product]) }
            return .nativeMembershipRestoreSubmitted
        }
        XCTAssertTrue(model.canRestore)
        XCTAssertNil(model.feedback)
        XCTAssertEqual(AndroidAuthURLProtocol.requestSnapshot().count, 2)
    }

    private func playProduct(_ environment: String) throws -> MembershipCatalogProduct {
        let data = Data("""
        {"id":"plus","plan":"plus","interval":"monthly","providers":[
        {"provider":"google_play","environment":"\(environment)","application_id":"ai.voucha.android",
        "product_id":"voucha.plus.monthly","base_plan_id":"monthly","offer_id":null,"sku_id":null,"price":null}]}
        """.utf8)
        let decoder = JSONDecoder()
        decoder.keyDecodingStrategy = .convertFromSnakeCase
        return try decoder.decode(MembershipCatalogProduct.self, from: data)
    }
}
