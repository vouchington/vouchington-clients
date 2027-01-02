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
        await model.restore { _, _, _, _ in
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
        await model.restore { _, user, _, catalog in
            XCTAssertFalse(model.canRestore)
            XCTAssertEqual(user, "one")
            XCTAssertEqual(catalog.plans.first?.product, "voucha.plus.monthly")
            return .nativeMembershipRestoreSubmitted
        }
        XCTAssertEqual(model.feedback, .nativeMembershipRestoreSubmitted)
        XCTAssertEqual(AndroidAuthURLProtocol.requestSnapshot().count, 2)
        await model.restore { _, _, _, _ in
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
        await model.restore { _, _, _, _ in
            XCTAssertEqual(model.feedback, .nativeMembershipRestoreInProgress)
            await model.restore { _, _, _, _ in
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

    func testPlayBridgeUsesBasePlanAndRejectsUnknownObservationStates() throws {
        let catalog = try XCTUnwrap(AndroidPlayCatalog([playProduct("test")]))
        let plans = try JSONSerialization.jsonObject(with: Data(catalog.encodedPlans().utf8))
        let rows = try XCTUnwrap(plans as? [[String: String]])
        XCTAssertEqual(rows.first?["basePlan"], "monthly")
        let result = try AndroidPlayCatalog.observations(from: #"[{"token":"fixture","status":"PENDING"}]"#)
        XCTAssertEqual(result.first?.token, "fixture")
        XCTAssertEqual(result.first?.status, .pending)
        XCTAssertThrowsError(try AndroidPlayCatalog.observations(from: #"[{"token":"fixture","status":"UNKNOWN"}]"#))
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
