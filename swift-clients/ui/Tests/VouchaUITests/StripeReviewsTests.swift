import Foundation
import ViewInspector
@testable import VouchaFeatures
import VouchaLocalization
import VouchaModels
import VouchaTestSupport
import XCTest

@MainActor
final class StripeReviewsTests: NativeRouteSurfaceViewModelTestCase {
    let path = "/api/v1/admin/membership-stripe-purchase-collision-reviews"
    let id = "70000000-0000-7000-8000-000000008411"

    func loaded() async throws -> StripeReviewsViewModel {
        CannedFeedURLProtocol.queuedHandlers[path] = [
            (ApiFixtureLoader.data("native.admin.stripe-reviews.page"), 200, 0),
            (ApiFixtureLoader.data("native.admin.stripe-reviews.after"), 200, 0)
        ]
        let model = try StripeReviewsViewModel(client: makeClient())
        await model.load()
        let cursor = try XCTUnwrap(model.after)
        await model.load(more: true)
        XCTAssertTrue(CannedFeedURLProtocol.capturedURLs.last?.query?.contains("after=" + cursor) == true)
        XCTAssertNil(model.after)
        let selected = try XCTUnwrap(model.rows.first)
        CannedFeedURLProtocol.handlers[path + "/" + id] = (
            ApiFixtureLoader.data("native.admin.stripe-reviews.detail"),
            200
        )
        await model.select(selected)
        XCTAssertEqual(model.detail, selected)
        return model
    }

    func testEmptyDismissalNeedsConfirmationAndIsNotRepeated() async throws {
        let model = try await loaded()
        let surface = StripeReviewsSurface(model: model)
        XCTAssertNoThrow(try surface.inspect().find(text: "Invoice in_fixture_collision"))
        XCTAssertNoThrow(try surface.inspect().find(button: "Close without reversal"))
        model.prepare(.dismiss)
        model.cancel()
        await model.confirm()
        XCTAssertFalse(CannedFeedURLProtocol.capturedMethods.contains("POST"))
        model.prepare(.dismiss)
        CannedFeedURLProtocol.handlers[path + "/" + id + "/disposition"] = (
            ApiFixtureLoader.data("native.admin.stripe-reviews.dismiss"), 200
        )
        await model.confirm()
        await model.confirm()
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods.filter { $0 == "POST" }.count, 1)
        let data = try XCTUnwrap(CannedFeedURLProtocol.capturedBodies.last ?? nil)
        XCTAssertEqual(try JSONSerialization.jsonObject(with: Data(data.utf8)) as? [String: String], [:])
        XCTAssertEqual(model.notice, .sharedMembershipStripeReviewDismissed)
        XCTAssertTrue(model.rows.isEmpty)
    }

    func testReversalValidatesAndSendsMinorUnitsAndUtcPeriod() async throws {
        let model = try await loaded()
        model.draft = StripeCaseDraft(
            price: "price_fixture_pro",
            currency: "USD",
            amount: "1250",
            start: "2026-11-01 00:00:00",
            end: "2026-12-01 00:00:00"
        )
        for amount in ["0", "9007199254740992", "1.25"] {
            model.draft.amount = amount
            model.prepare(.create)
            XCTAssertNil(model.decision)
            await model.confirm()
        }
        model.draft.amount = "1250"
        model.prepare(.create)
        CannedFeedURLProtocol.handlers[path + "/" + id + "/disposition"] = (
            ApiFixtureLoader.data("native.admin.stripe-reviews.reversal"), 200
        )
        await model.confirm()
        XCTAssertEqual(model.notice, .sharedMembershipStripeReviewCaseCreated)
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods.filter { $0 == "POST" }.count, 1)
        let data = try XCTUnwrap(CannedFeedURLProtocol.capturedBodies.last ?? nil)
        let body = try XCTUnwrap(JSONSerialization.jsonObject(with: Data(data.utf8)) as? [String: Any])
        let money = try XCTUnwrap(body["amount"] as? [String: Any])
        XCTAssertEqual(money["amount"] as? Int, 1_250)
        XCTAssertEqual(money["currency"] as? String, "usd")
        XCTAssertEqual(body["period_started_at"] as? String, "2026-11-01T00:00:00Z")
        XCTAssertEqual(body["period_ends_at"] as? String, "2026-12-01T00:00:00Z")
        XCTAssertEqual(body["stripe_price_id"] as? String, "price_fixture_pro")
    }

    func testUncertainResultAndDeactivationPreventReplay() async throws {
        let model = try await loaded()
        model.prepare(.dismiss)
        CannedFeedURLProtocol.handlers[path + "/" + id + "/disposition"] = (
            ApiFixtureLoader.data("native.admin.stripe-reviews.reversal"), 200
        )
        await model.confirm()
        XCTAssertEqual(model.notice, .sharedMembershipStripeReviewUnknown)
        XCTAssertNil(model.detail)
        await model.confirm()
        let row = try XCTUnwrap(model.rows.first)
        await model.select(row)
        XCTAssertEqual(model.detail, row)
        model.prepare(.dismiss)
        model.invalidate()
        await model.confirm()
        XCTAssertTrue(model.rows.isEmpty)
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods.filter { $0 == "POST" }.count, 1)
    }
}
