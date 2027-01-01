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

    func testMembershipGrantsOnlyShowsReviewsForTheSignedInAdministrator() throws {
        for admin in [false, true] {
            let surface = try NativeRouteDestinationSurface(
                entry: entry(for: .membershipGrants),
                client: makeClient(),
                routeMatch: nil,
                routeQuery: nil,
                isSignedIn: true,
                currentUserId: "staff",
                isAdministrator: admin,
                isSiteModerator: true,
                showSignIn: {}
            )
            let reviews = try? surface.membershipGrantContent.inspect().find(button: "Stripe purchase reviews")
            XCTAssertEqual(reviews != nil, admin)
        }
    }

    func testReviewListLoadsAnInvoiceAndKeepsItOnFailedContinuation() async throws {
        let model = try StripeReviewsViewModel(client: makeClient())
        let surface = StripeReviewsSurface(model: model)
        CannedFeedURLProtocol.handlers[path] = (ApiFixtureLoader.data("native.admin.stripe-reviews.page"), 200)
        try await surface.inspect().navigationStack().callTask()
        let cursor = try XCTUnwrap(model.after)
        XCTAssertNoThrow(try surface.inspect().find(button: "Invoice in_fixture_collision"))
        CannedFeedURLProtocol.handlers[path] = (Data("{}".utf8), 503)
        await model.load(more: true)
        XCTAssertEqual(model.after, cursor)
        XCTAssertEqual(model.notice, .message(.nativeSwiftModerationReportsActionFailed))
        XCTAssertNoThrow(try surface.inspect().find(button: "Invoice in_fixture_collision"))
        XCTAssertNoThrow(try surface.inspect().find(button: "Load more"))
        CannedFeedURLProtocol.handlers[path] = (ApiFixtureLoader.data("native.admin.stripe-reviews.after"), 200)
        await model.load()
        XCTAssertNoThrow(try surface.inspect().find(text: "No Stripe purchases need review."))
        try surface.inspect().navigationStack().callOnDisappear()
    }

    func testUnavailableOrMismatchedDetailCannotBeConfirmed() async throws {
        let model = try await loaded()
        model.cancel()
        let row = try XCTUnwrap(model.rows.first)
        let detail = ApiFixtureLoader.data("native.admin.stripe-reviews.detail")
        let changed = String(decoding: detail, as: UTF8.self)
            .replacingOccurrences(of: id, with: "70000000-0000-7000-8000-000000008412")
        for (data, status) in [(Data("{}".utf8), 403), (Data(changed.utf8), 200)] {
            CannedFeedURLProtocol.handlers[path + "/" + id] = (data, status)
            await model.select(row)
            XCTAssertNil(model.detail)
            XCTAssertEqual(model.notice, .message(.nativeSwiftModerationReportsActionFailed))
            model.prepare(.dismiss)
            await model.confirm()
        }
        XCTAssertFalse(CannedFeedURLProtocol.capturedMethods.contains("POST"))
    }

    func testEmptyDismissalNeedsConfirmationAndIsNotRepeated() async throws {
        let model = try await loaded()
        let surface = StripeReviewsSurface(model: model)
        XCTAssertNoThrow(try surface.inspect().find(text: "Invoice in_fixture_collision"))
        XCTAssertNoThrow(try surface.inspect().find(button: "Close without reversal"))
        try surface.inspect().find(button: "Close without reversal").tap()
        XCTAssertNotNil(model.decision)
        try surface.inspect().find(button: "Cancel").tap()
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
        XCTAssertEqual(model.notice, .message(.sharedMembershipStripeReviewDismissed))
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
        let surface = StripeReviewsSurface(model: model)
        try surface.inspect().find(button: "Create reversal case").tap()
        XCTAssertNoThrow(try surface.inspect().find(
            text: "Check the invoice and your decision before confirming. This closes the review."
        ))
        XCTAssertTrue(try surface.inspect().findAll(ViewType.TextField.self).isEmpty)
        CannedFeedURLProtocol.handlers[path + "/" + id + "/disposition"] = (
            ApiFixtureLoader.data("native.admin.stripe-reviews.reversal"), 200
        )
        await model.confirm()
        XCTAssertEqual(model.notice, .message(.sharedMembershipStripeReviewCaseCreated))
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

    func testPriceMismatchRetainsAnEditableDraftAndDuplicateIsDistinct() async throws {
        let model = try await loaded()
        let draft = StripeCaseDraft(
            price: "price_wrong", currency: "USD", amount: "1250",
            start: "2026-11-01 00:00:00", end: "2026-12-01 00:00:00"
        )
        let disposition = path + "/" + id + "/disposition"
        model.draft = draft
        model.prepare(.create)
        CannedFeedURLProtocol.handlers[disposition] = (Data(#"{"code":"INVALID_INPUT","message":"private"}"#.utf8), 400)
        await model.confirm()
        XCTAssertEqual(model.notice, .message(.sharedMembershipStripeReviewInvalid))
        XCTAssertNil(model.decision)
        XCTAssertEqual(model.draft, draft)
        let surface = StripeReviewsSurface(model: model)
        XCTAssertEqual(try surface.inspect().findAll(ViewType.TextField.self).count, 5)
        XCTAssertThrowsError(try surface.inspect().find(text: "private"))
        await model.confirm()
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(disposition), 1)
        model.draft.price = "price_fixture_pro"
        model.prepare(.create)
        CannedFeedURLProtocol.handlers[disposition] = (Data(#"{"code":"CONFLICT"}"#.utf8), 409)
        await model.confirm()
        XCTAssertEqual(model.notice, .message(.sharedMembershipStripeReviewDuplicate))
        XCTAssertNil(model.detail)
        XCTAssertEqual(model.draft, StripeCaseDraft())
        XCTAssertNoThrow(try surface.inspect().find(text: "A reversal case already exists for this invoice."))
    }

    func testMissingReviewLeavesNoStaleActionAfterReadOrDecision() async throws {
        for duringWrite in [false, true] {
            let model = try await loaded()
            let route = path + "/" + id
            if duringWrite {
                model.prepare(.dismiss)
                CannedFeedURLProtocol.handlers[route + "/disposition"] = (Data("{}".utf8), 404)
                await model.confirm()
            } else {
                model.cancel()
                CannedFeedURLProtocol.handlers[route] = (Data("{}".utf8), 404)
                let row = try XCTUnwrap(model.rows.first)
                await model.select(row)
            }
            XCTAssertTrue(model.rows.isEmpty)
            XCTAssertNil(model.detail)
            XCTAssertEqual(model.notice, .message(.sharedMembershipStripeReviewUnavailable))
        }
    }

    func testUnmappedClientRefusalsReachTheAdministratorOnReadsAndDecisions() async throws {
        let model = try await loaded()
        let refusal = Data(#"{"code":"OTHER","message":"Fixture refusal"}"#.utf8)
        CannedFeedURLProtocol.handlers[path + "/" + id + "/disposition"] = (refusal, 422)
        model.prepare(.dismiss)
        await model.confirm()
        XCTAssertEqual(model.notice, .userContent("Fixture refusal"))
        let surface = StripeReviewsSurface(model: model)
        XCTAssertNoThrow(try surface.inspect().find(text: "Fixture refusal"))
        let row = try XCTUnwrap(model.rows.first)
        CannedFeedURLProtocol.handlers[path + "/" + id] = (refusal, 429)
        await model.select(row)
        XCTAssertEqual(model.notice, .userContent("Fixture refusal"))
        CannedFeedURLProtocol.handlers[path] = (refusal, 429)
        await model.load()
        XCTAssertEqual(model.notice, .userContent("Fixture refusal"))
    }

    func testRefusalsWithoutMessagesAreDistinctFromAnUnconfirmedTimeout() async throws {
        for status in [403, 422, 408] {
            let model = try await loaded()
            model.prepare(.dismiss)
            let body = status == 408 ? #"{"code":"TIMEOUT","message":"Request timed out"}"# : #"{"code":"OTHER"}"#
            CannedFeedURLProtocol.handlers[path + "/" + id + "/disposition"] = (Data(body.utf8), status)
            await model.confirm()
            let expected: UiMessageKey = status == 408
                ? .sharedMembershipStripeReviewUnknown : .nativeSwiftModerationReportsActionFailed
            XCTAssertEqual(model.notice, .message(expected))
            XCTAssertNil(model.detail)
        }
    }

    func testServerFailureDoesNotClaimAConfirmedRefusal() async throws {
        let model = try await loaded()
        model.draft = StripeCaseDraft(
            price: "price_fixture_pro", currency: "USD", amount: "1250",
            start: "2026-11-01 00:00:00", end: "2026-12-01 00:00:00"
        )
        model.prepare(.create)
        CannedFeedURLProtocol.handlers[path + "/" + id + "/disposition"] = (Data(#"{"code":"CONFLICT"}"#.utf8), 503)
        await model.confirm()
        XCTAssertEqual(model.notice, .message(.sharedMembershipStripeReviewUnknown))
        XCTAssertNil(model.detail)
    }

    func testUncertainResultAndDeactivationPreventReplay() async throws {
        let model = try await loaded()
        model.prepare(.dismiss)
        CannedFeedURLProtocol.handlers[path + "/" + id + "/disposition"] = (
            ApiFixtureLoader.data("native.admin.stripe-reviews.reversal"), 200
        )
        await model.confirm()
        XCTAssertEqual(model.notice, .message(.sharedMembershipStripeReviewUnknown))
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
