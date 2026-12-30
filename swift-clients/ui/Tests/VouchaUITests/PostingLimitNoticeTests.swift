import Foundation
import ViewInspector
@testable import VouchaAPI
@testable import VouchaFeatures
import VouchaLocalization
import XCTest

@MainActor
final class PostingLimitNoticeTests: NativeRouteSurfaceViewModelTestCase {
    func testComposerOnlyOffersPlansForEligibleQuotaAndKeepsTheDraft() async throws {
        let client = try makeClient()
        let model = NativePostComposeViewModel(client: client)
        model.title = "Travel plans"
        model.bodyText = "Where should we go? #travel"
        let surface = NativePostComposeSurface(client: client)
        for kind in ["quota", "nested", "cooldown"] {
            let fixture = ApiFixtureLoader.data("native.posts.create." + (kind == "nested" ? "quota" : kind))
            CannedFeedURLProtocol.handlers["/api/v1/posts"] = (
                kind == "nested" ? Data(#"{"error":"#.utf8) + fixture + Data("}".utf8) : fixture,
                429
            )
            model.turnstileToken = "test-token"
            await model.publish()
            XCTAssertEqual(model.title, "Travel plans")
            XCTAssertEqual(model.bodyText, "Where should we go? #travel")
            XCTAssertNil(model.turnstileToken)
            let status = try surface.composeStatus(viewModel: model).inspect()
            let limit = try XCTUnwrap(model.postingLimit)
            XCTAssertEqual(limit.seconds, 420)
            let text = limit.message(locale: Locale(identifier: "en-US"))
            XCTAssertEqual(text, "You have reached the posting limit. You can try again in 7 minutes.")
            XCTAssertTrue(try status.findAll(ViewType.Text.self).map { try $0.string() }.contains(
                limit.message(locale: surface.nativeUiLocale)
            ))
            let plans = uiEnglish(.nativeSwiftTagManagementViewPlans)
            if kind != "cooldown" {
                try status.find(button: plans).tap()
                XCTAssertTrue(model.showingPlans)
                XCTAssertEqual(surface.plansDestination.entry.destinationIdentifier, .plans)
                model.showingPlans = false
                XCTAssertEqual(model.title, "Travel plans")
                XCTAssertEqual(model.bodyText, "Where should we go? #travel")
            } else {
                XCTAssertThrowsError(try status.find(button: plans))
            }
        }
    }

    func testMissingWaitAndUpgradeHintOnCooldown() async throws {
        let client = try makeClient()
        let model = NativePostComposeViewModel(client: client)
        model.title = "Title"
        model.bodyText = "Body"
        model.turnstileToken = "test-token"
        let response = #"{"message":"Wait","code":"POSTING_COOLDOWN","can_upgrade":true}"#
        CannedFeedURLProtocol.handlers["/api/v1/posts"] = (Data(response.utf8), 429)
        await model.publish()
        let notice = try XCTUnwrap(model.postingLimit)
        XCTAssertFalse(notice.canUpgrade)
        CannedFeedURLProtocol.setResponseHeaders(["Retry-After": "45"], path: "/api/v1/posts")
        model.turnstileToken = "replacement-token"
        await model.publish()
        XCTAssertEqual(model.postingLimit?.seconds, 45)
        let body = #"{"code":"POSTING_COOLDOWN","retry_after_seconds":61}"#
        CannedFeedURLProtocol.handlers["/api/v1/posts"] = (Data(body.utf8), 429)
        model.turnstileToken = "next-token"
        await model.publish()
        let wait = try XCTUnwrap(model.postingLimit)
        XCTAssertEqual(wait.seconds, 61)
        XCTAssertTrue(wait.message(locale: Locale(identifier: "en-US")).contains("in 2 minutes"))
        XCTAssertEqual(
            notice.message(locale: Locale(identifier: "en-US")),
            "You have reached the posting limit. Please try again later."
        )
    }
}
