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
            let started = Date()
            await model.publish()
            XCTAssertEqual(model.title, "Travel plans")
            XCTAssertEqual(model.bodyText, "Where should we go? #travel")
            XCTAssertNil(model.turnstileToken)
            let status = try surface.composeStatus(viewModel: model).inspect()
            let limit = try XCTUnwrap(model.postingLimit)
            let deadline = try XCTUnwrap(limit.retryAt)
            XCTAssertGreaterThanOrEqual(deadline, started.addingTimeInterval(420))
            XCTAssertLessThanOrEqual(deadline, Date().addingTimeInterval(420))
            let text = limit.message(locale: Locale(identifier: "en-US"))
            XCTAssertTrue(text.hasPrefix("You have reached the posting limit. You can try again "))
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

    func testMalformedDelayUsesHeaderAndRendersTheOriginalDeadline() throws {
        let body = #"{"code":"CONTRIBUTION_QUOTA_EXCEEDED","retry_after_seconds":"bad","can_upgrade":true}"#
        let failure = ContributionAdmissionFailure(
            statusCode: 429, code: "CONTRIBUTION_QUOTA_EXCEEDED", responseBody: Data(body.utf8), retryAfter: 45
        )
        let received = Date(timeIntervalSince1970: 1_000)
        let notice = try XCTUnwrap(PostingLimitNotice(failure, receivedAt: received))
        XCTAssertTrue(notice.canUpgrade)
        let expected = Date(timeIntervalSince1970: 1_045)
        XCTAssertEqual(notice.retryAt, expected)
        let locale = Locale(identifier: "en-US")
        let deadline = expected.formatted(Date.FormatStyle(date: .abbreviated, time: .standard).locale(locale))
        XCTAssertTrue(notice.message(locale: locale).contains(deadline))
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
        let started = Date()
        model.turnstileToken = "replacement-token"
        await model.publish()
        let headerDeadline = try XCTUnwrap(model.postingLimit?.retryAt)
        XCTAssertGreaterThanOrEqual(headerDeadline, started.addingTimeInterval(45))
        XCTAssertLessThanOrEqual(headerDeadline, Date().addingTimeInterval(45))
        let body = #"{"code":"POSTING_COOLDOWN","retry_after_seconds":61}"#
        CannedFeedURLProtocol.handlers["/api/v1/posts"] = (Data(body.utf8), 429)
        model.turnstileToken = "next-token"
        await model.publish()
        let wait = try XCTUnwrap(model.postingLimit)
        let bodyDeadline = try XCTUnwrap(wait.retryAt)
        XCTAssertGreaterThanOrEqual(bodyDeadline, started.addingTimeInterval(61))
        XCTAssertLessThanOrEqual(bodyDeadline, Date().addingTimeInterval(61))
        XCTAssertEqual(
            notice.message(locale: Locale(identifier: "en-US")),
            "You have reached the posting limit. Please try again later."
        )
    }

    func testOversizedBodyWaitFallsBackToTheHeaderWithoutOverflowing() throws {
        let body = #"{"code":"POSTING_COOLDOWN","retry_after_seconds":2147483648}"#
        let received = Date(timeIntervalSince1970: 10_000)
        for (header, wait) in [(4.1, 5.0), (0.0, nil), (2_147_483_648.0, nil)] as [(Double, Double?)] {
            let failure = ContributionAdmissionFailure(
                statusCode: 429, code: "POSTING_COOLDOWN", responseBody: Data(body.utf8), retryAfter: header
            )
            let notice = try XCTUnwrap(PostingLimitNotice(failure, receivedAt: received))
            XCTAssertEqual(notice.retryAt, wait.map { received.addingTimeInterval($0) })
        }
    }

    func testCooldownKeepsReplyOpenAndOnlyShowsTheNoticeOnThatDraft() async throws {
        let path = "/api/v1/posts"
        CannedFeedURLProtocol.handlers[path] = (ApiFixtureLoader.data("native.posts.create.cooldown"), 429)
        let draft = NativeCommentThreadComposerState(kind: .reply(parentId: "a"), markdown: "Reply draft")
        let surface = try NativeCommentThreadSurface(
            client: makeClient(), routeMatch: nil, currentUserId: "viewer",
            isSignedIn: true, composer: draft, showSignIn: {}
        )
        try await ViewHosting.host(surface) {
            let sheet = try surface.inspect().scrollView().sheet().find(NativeCommentThreadComposerSheet.self)
            let start = Date()
            try await sheet.actualView().onSubmit(draft)
            let notice = try XCTUnwrap(sheet.actualView().viewModel?.replyLimit?.notice)
            XCTAssertGreaterThanOrEqual(try XCTUnwrap(notice.retryAt), start.addingTimeInterval(420))
            let message = notice.message(locale: surface.nativeUiLocale)
            let retained = try surface.inspect().scrollView().sheet()
            XCTAssertNoThrow(try retained.find(text: message))
            XCTAssertEqual(try retained.find(ViewType.TextEditor.self).input(), "Reply draft")
            let next = surface.composerSheet(for: .init(kind: .reply(parentId: "a"), markdown: "Different draft"))
            XCTAssertThrowsError(try next.inspect().find(text: message))
            let requests = CannedFeedURLProtocol.capturedRequests.filter { $0.url.path == path && $0.method == "POST" }
            XCTAssertEqual(requests.count, 1)
        }
    }
}
