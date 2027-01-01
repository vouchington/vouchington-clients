import Foundation
import ViewInspector
@testable import VouchaAPI
import VouchaCore
import VouchaDesignSystem
@testable import VouchaFeatures
import VouchaLocalization
import VouchaModels
import XCTest

@MainActor
final class NotificationRowContentTests: XCTestCase {
    private typealias Support = NotificationTextTestSupport

    override func setUp() {
        super.setUp()
        CannedFeedURLProtocol.handlers = [:]
        CannedFeedURLProtocol.queuedHandlers = [:]
        CannedFeedURLProtocol.capturedURLs = []
    }

    private func makeViewModel() -> NotificationsListViewModel {
        let config = AppConfig(baseURL: URL(string: "http://localhost:2999")!, turnstileSiteKey: "test-site-key")
        let client = APIClient(
            config: config,
            cookieStorage: HTTPCookieStorage(),
            protocolClasses: [CannedFeedURLProtocol.self]
        )
        return NotificationsListViewModel(client: client)
    }

    func testViewModelRendersFixtureRowsFromHydrationMaps() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications"] = (
            ApiFixtureLoader.data("swift.notifications.default"),
            200
        )
        let viewModel = makeViewModel()
        await viewModel.load()
        let rendered = viewModel.items.map { notification -> RenderedNotification in
            let content = viewModel.content(for: notification)
            return RenderedNotification(title: uiEnglish(content.title), body: content.body.map(uiEnglish))
        }
        XCTAssertEqual(rendered.count, 4)
        XCTAssertEqual(rendered[0], RenderedNotification(title: "New discussion from @testuser", body: "Fixture post"))
        XCTAssertEqual(rendered[1].title, "Your application to Test Community was approved")
        XCTAssertEqual(rendered[1].body, "You are now a member of Test Community.")
        XCTAssertEqual(rendered[2].title, "New application to join Test Community")
        XCTAssertEqual(rendered[2].body, "Review the applications for Test Community.")
        XCTAssertEqual(rendered[3].title, "Your weekly community activity")
        XCTAssertTrue(try XCTUnwrap(rendered[3].body).hasPrefix("1 community: 2 joined, 0 departed (net 2)"))
    }

    func testTopicClaimDecisionsRenderTheirLocalizedTitles() async {
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications"] = (
            ApiFixtureLoader.data("native.notifications.topic-claims"),
            200
        )
        let viewModel = makeViewModel()
        await viewModel.load()
        XCTAssertEqual(viewModel.items.map(\.entityType), [.topicClaim, .topicClaim, .topicClaim])
        let rows = viewModel.items.map { viewModel.content(for: $0) }
        XCTAssertEqual(rows.map { uiEnglish($0.title) }, [
            "Your topic claim was verified",
            "Your topic claim was rejected",
            "Your topic claim was revoked"
        ])
        XCTAssertTrue(rows.allSatisfy { $0.body == nil })
    }

    func testClaimDecisionFollowsTheNotifiedClaimAfterATopicMerge() async throws {
        let topic = "00000000-0000-7000-8000-000000000301"
        let path = "/api/v1/topics/\(topic)/claims"
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications"] = (
            ApiFixtureLoader.data("native.notifications.topic-claims"), 200
        )
        let model = makeViewModel()
        await model.load()
        let targets = model.items.compactMap { ClaimDecision($0, path: $0.targetPath ?? "") }
        XCTAssertEqual(targets.count, 3)
        let target = try XCTUnwrap(targets.first { $0.title == .notificationsKindTopicClaimRejectedTitle })
        XCTAssertNil(ClaimDecision(model.items[0], path: "/topic-claims/other/topic"))
        let destination = "00000000-0000-7000-8000-000000000302"
        let json = """
        {"results":[
          {"id":"other","topic_id":"\(topic)","topic_name":"Other","claimed_role":"Other","state":"pending"},
          {"id":"\(target.id)","topic_id":"\(destination)","topic_name":"Example","claimed_role":"Owner",
           "state":"rejected","rejection_reason":"Missing evidence"}],"page_info":{"has_next_page":false}}
        """
        let first = """
        {"results":[],"page_info":{"has_next_page":true,"end_cursor":"key+/="}}
        """
        CannedFeedURLProtocol.queuedHandlers[path] = [
            (Data(first.utf8), 200, 0), (Data(), 503, 0), (Data(json.utf8), 200, 0)
        ]
        let sheet = ClaimDecisionView(target: target, client: model.client)
        func load() async throws {
            try await sheet.inspect().navigationStack().callTask(id: sheet.loading.requestId)
        }
        try await load()
        XCTAssertTrue(sheet.loading.pages.items.isEmpty)
        let initial = sheet.loading.requestId
        try sheet.inspect().find(ViewType.Button.self).tap()
        XCTAssertNotEqual(sheet.loading.requestId, initial)
        try await load()
        XCTAssertNotNil(sheet.loading.pages.lastError)
        XCTAssertNoThrow(try sheet.inspect().find(text: "This content is unavailable."))
        try sheet.inspect().find(button: uiEnglish(.message(.nativeCommonRetry))).tap()
        try await load()
        XCTAssertEqual(sheet.loading.pages.items.map(\.id), ["00000000-0000-7000-8000-000000000401"])
        let view = try sheet.inspect().find(ClaimDecisionDetailView.self)
        XCTAssertNoThrow(try view.find(text: "Example"))
        XCTAssertNoThrow(try view.find(text: "Missing evidence"))
        let request = try XCTUnwrap(CannedFeedURLProtocol.capturedURLs.last)
        let query = try XCTUnwrap(URLComponents(url: request, resolvingAgainstBaseURL: false)?.queryItems)
        XCTAssertEqual(query.first { $0.name == "mine_only" }?.value, "true")
        XCTAssertEqual(query.first { $0.name == "after" }?.value, "key+/=")
    }

    func testThrottledClaimDecisionShowsOnlyTheCurrentWait() async throws {
        defer { CannedFeedURLProtocol.reset() }
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications"] = (
            ApiFixtureLoader.data("native.notifications.topic-claims"), 200
        )
        let model = makeViewModel()
        await model.load()
        let row = try XCTUnwrap(model.items.first { $0.kind == .topicClaimVerified })
        let target = try XCTUnwrap(ClaimDecision(row, path: row.targetPath ?? ""))
        let path = "/api/v1/topics/\(target.topicId)/claims"
        let now = Date(timeIntervalSince1970: 100)
        let client = try APIClient(
            config: AppConfig(baseURL: XCTUnwrap(URL(string: "http://localhost:2999")), turnstileSiteKey: "test"),
            cookieStorage: HTTPCookieStorage(),
            protocolClasses: [CannedFeedURLProtocol.self],
            now: { now }
        )
        let sheet = ClaimDecisionView(target: target, client: client)
        CannedFeedURLProtocol.handlers[path] = (Data("{}".utf8), 429)
        CannedFeedURLProtocol.setResponseHeaders(["Retry-After": "75"], path: path)
        let wait = UiMessages.date(
            now.addingTimeInterval(75),
            time: .standard,
            locale: Locale.current,
            timeZone: .current
        )
        try await sheet.inspect().navigationStack().callTask(id: sheet.loading.requestId)
        XCTAssertNoThrow(try sheet.inspect().find(text: "Too many requests. Please try again later."))
        XCTAssertNoThrow(try sheet.inspect().find(text: wait))
        CannedFeedURLProtocol.setResponseHeaders([:], path: path)
        try sheet.inspect().find(button: uiEnglish(.message(.nativeCommonRetry))).tap()
        try await sheet.inspect().navigationStack().callTask(id: sheet.loading.requestId)
        XCTAssertNoThrow(try sheet.inspect().find(text: "Too many requests. Please try again later."))
        XCTAssertThrowsError(try sheet.inspect().find(text: wait))
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 2)
    }

    func testVerificationNoticeShowsCurrentRevocationAndClearsReadErrors() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications"] = (
            ApiFixtureLoader.data("native.notifications.topic-claims"), 200
        )
        let model = makeViewModel()
        await model.load()
        let row = try XCTUnwrap(model.items.first { $0.kind == .topicClaimVerified })
        let target = try XCTUnwrap(ClaimDecision(row, path: row.targetPath ?? ""))
        let path = "/api/v1/topics/\(target.topicId)/claims"
        let json = """
        {"results":[{"id":"\(target.id)","topic_name":"Example","claimed_role":"Owner","state":"revoked",
                     "revocation_reason":"Role ended","rejection_reason":"Wrong reason"}],
         "page_info":{"has_next_page":false}}
        """
        let refusal = Data(#"{"message":"Private details"}"#.utf8)
        let mfa = Data(#"{"code":"STAFF_MFA_REQUIRED"}"#.utf8)
        CannedFeedURLProtocol.queuedHandlers[path] = [
            (refusal, 403, 0), (mfa, 403, 0), (refusal, 401, 0), (Data(json.utf8), 200, 0)
        ]
        let sheet = ClaimDecisionView(target: target, client: model.client)
        func load() async throws {
            try await sheet.inspect().navigationStack().callTask(id: sheet.loading.requestId)
        }
        for message in ["Restricted", "Sign in with two-factor to use your staff tools", "Sign in to continue"] {
            try await load()
            XCTAssertNoThrow(try sheet.inspect().find(text: message))
            XCTAssertThrowsError(try sheet.inspect().find(text: "Private details"))
            try sheet.inspect().find(button: uiEnglish(.message(.nativeCommonRetry))).tap()
        }
        try await load()
        XCTAssertNoThrow(try sheet.inspect().find(text: "Your topic claim was revoked"))
        XCTAssertNoThrow(try sheet.inspect().find(text: "Role ended"))
        XCTAssertThrowsError(try sheet.inspect().find(text: "Your topic claim was verified"))
        XCTAssertThrowsError(try sheet.inspect().find(text: "Wrong reason"))
        XCTAssertThrowsError(try sheet.inspect().find(text: "Sign in to continue"))
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 4)
    }

    func testEachRowRendersFromItsOwnPageHydrationAndResetClearsIt() async {
        let path = "/api/v1/my/notifications"
        CannedFeedURLProtocol.queuedHandlers[path] = [
            (
                Support.pageJSON(
                    kind: "follow",
                    id: "n-first",
                    hasNext: true,
                    hydration: ["actors": Support.actors("u2", "alice")]
                ),
                200,
                0
            ),
            (Support.pageJSON(kind: "follow", id: "n-later"), 200, 0)
        ]
        let viewModel = makeViewModel()
        await viewModel.load()
        await viewModel.loadNextPage()
        XCTAssertEqual(viewModel.items.map(\.id), ["n-first", "n-later"])
        let first = viewModel.items[0]
        XCTAssertEqual(uiEnglish(viewModel.content(for: first).title), "@alice started following you")
        // The later page references u2 but omits it from `actors`, so that actor is gone for that row.
        XCTAssertEqual(uiEnglish(viewModel.content(for: viewModel.items[1]).title), "Someone started following you")
        viewModel.reset()
        XCTAssertEqual(uiEnglish(viewModel.content(for: first).title), "Someone started following you")
    }

    func testCardShowsTheWholeSenderNoteAboveTheExcerpt() throws {
        let note = String(repeating: "Read this part.\n", count: 30) + "Last line"
        let notification = try Support.notification("post_manual_send", fields: ["sent_by_id": "u3", "post_id": "p1"])
        let content = try NotificationTextRenderer.render(
            notification,
            hydration: Support.hydration([
                "actors": Support.actors("u3", "carol"), "posts": Support.post(type: "review"),
                "public_texts": ["n1": note]
            ]),
            webOrigin: Support.webOrigin
        )
        let card = NotificationCard(
            notification: notification, title: content.title, detail: content.excerpt, senderNote: content.senderNote
        )
        let inspected = try card.inspect()
        XCTAssertNoThrow(try inspected.find(text: "@carol sent you a review"))
        XCTAssertNil(try inspected.find(text: note).lineLimit())
        XCTAssertEqual(try inspected.find(text: "Hello world").lineLimit(), 3)
    }

    func testCardShowsTitleAndBodyForRowsWithBody() throws {
        let notification = try Support.notification("report_reviewed")
        let content = NotificationTextRenderer.render(
            notification,
            hydration: NotificationHydration(),
            webOrigin: Support.webOrigin
        )
        let card = NotificationCard(notification: notification, title: content.title, detail: content.body)
        let inspected = try card.inspect()
        XCTAssertNoThrow(try inspected.find(text: "Your report was reviewed"))
        XCTAssertNoThrow(try inspected.find(text: "Thanks for helping keep Vouchington safe."))
    }

    func testCardOmitsBodyForTitleOnlyRows() throws {
        let notification = try Support.notification("modmail")
        let content = NotificationTextRenderer.render(
            notification,
            hydration: NotificationHydration(),
            webOrigin: Support.webOrigin
        )
        XCTAssertNil(content.body)
        let card = NotificationCard(
            notification: notification,
            title: content.title,
            detail: content.body,
            isRead: true
        )
        let inspected = try card.inspect()
        XCTAssertNoThrow(try inspected.find(text: "New modmail message"))
        XCTAssertEqual(try inspected.findAll(ViewType.Text.self).count, 2)
    }
}
