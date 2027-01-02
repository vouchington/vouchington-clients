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

final class AndroidMembershipTests: XCTestCase {
    override func setUp() {
        super.setUp()
        AndroidAuthURLProtocol.resetRequests()
    }

    override func tearDown() {
        AndroidAuthURLProtocol.resetRequests()
        super.tearDown()
    }

    @MainActor
    func testFailureRetryAndSessionFence() async throws {
        let client = try makeClient()
        let model = AndroidMembershipModel(
            client: client, userID: "one", epoch: client.sessionEpoch, currentUserID: { "one" }
        )
        AndroidAuthURLProtocol.setIdentity(Data("{}".utf8))
        await model.load()
        XCTAssertTrue(model.failed)
        XCTAssertNil(model.plan)
        XCTAssertNil(model.status)
        AndroidAuthURLProtocol.setIdentity(Data(#"{"membership":null}"#.utf8))
        await model.load()
        XCTAssertFalse(model.failed)
        XCTAssertEqual(model.plan, .nativeSwiftMembershipFree)
        XCTAssertEqual(model.status, .nativeSwiftMembershipNoActiveMembership)
        client.fenceSessionRequests()
        XCTAssertNil(model.overview)
        await model.load()
        XCTAssertFalse(model.failed)
        let requests = AndroidAuthURLProtocol.requestSnapshot()
        XCTAssertEqual(requests.map(\.httpMethod), ["GET", "GET"])
        XCTAssertEqual(requests.map { $0.url?.path }, Array(repeating: "/api/v1/memberships/me", count: 2))
    }

    @MainActor
    func testLocalizedPlanAndStatus() async throws {
        let client = try makeClient()
        let model = AndroidMembershipModel(
            client: client, userID: "one", epoch: client.sessionEpoch, currentUserID: { "one" }
        )
        func check(
            _ plan: String, _ status: String, _ cancels: Bool, _ title: UiMessageKey, _ state: UiMessageKey
        ) async {
            AndroidAuthURLProtocol.setIdentity(Data("""
            {"membership":{"plan":"\(plan)","status":"\(status)","cancel_at_period_end":\(cancels)}}
            """.utf8))
            await model.load()
            XCTAssertEqual(model.plan, title)
            XCTAssertEqual(model.status, state)
        }
        await check("plus", "active", false, .nativeSwiftPresentationValuesPlus, .nativeSwiftMembershipActive)
        await check(
            "pro",
            "active",
            true,
            .nativeSwiftPresentationValuesPro,
            .nativeSwiftMembershipActiveCancelsAtPeriodEnd
        )
        await check("pro", "past_due", false, .nativeSwiftPresentationValuesPro, .nativeSwiftMembershipPastDue)
        await check("pro", "expired", false, .nativeSwiftPresentationValuesPro, .nativeSwiftMembershipExpired)
        await check("pro", "cancelled", false, .nativeSwiftPresentationValuesPro, .nativeSwiftMembershipCancelled)
        await check("pro", "paused", false, .nativeSwiftPresentationValuesPro, .nativeSwiftMembershipPaused)
        await check(
            "other",
            "other",
            false,
            .nativeSwiftMembershipNativeBillingUnavailable,
            .nativeSwiftMembershipNativeBillingUnavailable
        )
    }

    @MainActor
    func testLateResultsCannotReplaceTheNextAccountOrDismissedScreen() async throws {
        let client = try makeClient()
        for fence in ["account", "dismiss", "epoch"] {
            let owner = Owner()
            let model = AndroidMembershipModel(
                client: client, userID: "one", epoch: client.sessionEpoch,
                currentUserID: { owner.id },
                read: {
                    XCTAssertTrue(owner.model?.busy == true)
                    switch fence {
                    case "account": owner.id = "two"
                    case "dismiss": owner.model?.reset()
                    default: client.fenceSessionRequests()
                    }
                    return try JSONDecoder().decode(
                        NativeMembershipOverview.self,
                        from: Data(#"{"membership":null}"#.utf8)
                    )
                }
            )
            owner.model = model
            await model.load()
            XCTAssertFalse(model.busy)
            XCTAssertNil(model.overview)
            XCTAssertFalse(model.failed)
        }
    }

    @MainActor
    private final class Owner {
        var id = "one"
        weak var model: AndroidMembershipModel?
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

    private func makeClient() throws -> APIClient {
        try APIClient(
            config: AppConfig(baseURL: XCTUnwrap(URL(string: "https://example.test"))),
            cookieStorage: XCTUnwrap(URLSessionConfiguration.ephemeral.httpCookieStorage),
            protocolClasses: [AndroidAuthURLProtocol.self]
        )
    }
}
