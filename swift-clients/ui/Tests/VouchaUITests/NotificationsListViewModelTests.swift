import Foundation
import VouchaAPI
import VouchaAuth
import VouchaCore
@testable import VouchaFeatures
import VouchaModels
import XCTest

// MARK: - NotificationsListViewModel

@MainActor
final class NotificationsListViewModelTests: XCTestCase {
    override func setUp() {
        super.setUp()
        CannedFeedURLProtocol.handlers = [:]
        CannedFeedURLProtocol.capturedURLs = []
    }

    private func makeViewModel() -> NotificationsListViewModel {
        let config = AppConfig(baseURL: URL(string: "http://localhost:2999")!, turnstileSiteKey: "test-site-key")
        let apiClient = APIClient(
            config: config,
            cookieStorage: HTTPCookieStorage(),
            protocolClasses: [CannedFeedURLProtocol.self]
        )
        return NotificationsListViewModel(client: apiClient)
    }

    private func makeNotificationsPage(
        ids: [String],
        hasMore: Bool,
        endCursor: String? = nil,
        readAt: String? = nil
    ) -> Data {
        let items = ids.map { id in
            "\"\(id)\":{\"id\":\"\(id)\",\"user_id\":\"u1\",\"entity_type\":\"post\",\"post_id\":null,\"rss_feed_item_id\":null,\"actor_user_id\":null,\"community_id\":null,\"conversation_id\":null,\"moderation_report_id\":null,\"review_dispute_id\":null,\"user_warning_id\":null,\"copyright_notice_id\":null,\"household_id\":null,\"kind\":\"post_removed\",\"params\":{},\"sent_by_id\":null,\"moderation_appeal_id\":null,\"community_application_id\":null,\"copyright_notice_delivery_work_item_id\":null,\"top_post_id\":null,\"event_key\":null,\"target_path\":null,\"target_entity\":null,\"target_intent\":null,\"read_at\":\(readAt.map { "\"\($0)\"" } ?? "null"),\"created_at\":\"2024-01-01T00:00:00Z\",\"updated_at\":\"2024-01-01T00:00:00Z\",\"pushed_at\":null}"
        }.joined(separator: ",")
        let results = ids.map { "{\"id\":\"\($0)\",\"read_at\":null}" }.joined(separator: ",")
        let cursor = endCursor.map { "\"\($0)\"" } ?? "null"
        return Data("""
        {"results":[\(results)],"page_info":{"has_next_page":\(hasMore),"end_cursor":\(cursor)},"notifications":{\(
            items
        )}}
        """.utf8)
    }

    func testInitialState() {
        let vm = makeViewModel()
        XCTAssertTrue(vm.items.isEmpty)
        XCTAssertFalse(vm.hasMore)
        XCTAssertFalse(vm.isLoading)
        if case .idle = vm.state {} else {
            XCTFail("Expected .idle state")
        }
    }

    func testReloadDropsWithdrawnNoteButRetainsTheArticleExcerpt() async throws {
        let path = "/api/v1/my/notifications"
        let model = makeViewModel()
        for note in ["Take a look", nil] {
            CannedFeedURLProtocol.handlers[path] = (NotificationTextTestSupport.pageJSON(
                kind: "rss_item_manual_send", id: "delivery",
                fields: ["sent_by_id": "u2", "rss_feed_item_id": "r1"],
                hydration: [
                    "actors": NotificationTextTestSupport.actors(),
                    "rss_feed_items": ["r1": ["id": "r1", "feed_name": "Daily", "snippet": "Story"]],
                    "public_texts": note.map { ["delivery": $0] } ?? ["other": "Unrelated"]
                ]
            ), 200)
            await model.reload()
            let item = try XCTUnwrap(model.items.first)
            let content = model.content(for: item)
            XCTAssertEqual(uiEnglish(content.title), "@alice sent you an article")
            XCTAssertEqual(content.body.map(uiEnglish), note == nil ? "Story" : "Take a look\nStory")
        }
    }

    func testLoadSuccessTransitionsToLoaded() async {
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications"] = (
            ApiFixtureLoader.data("swift.notifications.default"),
            200
        )
        let vm = makeViewModel()
        await vm.load()
        if case .loaded = vm.state {} else {
            XCTFail("Expected .loaded state")
        }
        XCTAssertEqual(
            vm.items.map(\.entityType),
            [.post, .communityApplicationDecision, .communityApplicationReceived, .communityActivityDigest]
        )
        XCTAssertFalse(vm.hasMore)
    }

    func testLoadEmptyResultsTransitionsToLoaded() async {
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications"] = (
            makeNotificationsPage(ids: [], hasMore: false),
            200
        )
        let vm = makeViewModel()
        await vm.load()
        if case .loaded = vm.state {} else {
            XCTFail("Expected .loaded state")
        }
        XCTAssertTrue(vm.items.isEmpty)
    }

    func testPaginationAccumulatesItems() async {
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications"] = (
            makeNotificationsPage(ids: ["n1", "n2"], hasMore: true, endCursor: "c2"),
            200
        )
        let vm = makeViewModel()
        await vm.loadNextPage()
        XCTAssertEqual(vm.items.count, 2)
        XCTAssertTrue(vm.hasMore)
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications"] = (
            makeNotificationsPage(ids: ["n3"], hasMore: false),
            200
        )
        await vm.loadNextPage()
        XCTAssertEqual(vm.items.count, 3)
        XCTAssertFalse(vm.hasMore)
    }

    func testCursorForwardedInSecondRequest() async {
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications"] = (
            makeNotificationsPage(ids: ["n1"], hasMore: true, endCursor: "cursorA"),
            200
        )
        let vm = makeViewModel()
        await vm.loadNextPage()
        CannedFeedURLProtocol.capturedURLs = []
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications"] = (
            makeNotificationsPage(ids: ["n2"], hasMore: false),
            200
        )
        await vm.loadNextPage()
        let components = CannedFeedURLProtocol.capturedURLs.first.flatMap {
            URLComponents(url: $0, resolvingAgainstBaseURL: false)
        }
        XCTAssertEqual(
            components?.queryItems?.first(where: { $0.name == "after" })?.value,
            "cursorA"
        )
    }

    func testUnauthorizedErrorTransitionsToVouchaError() async {
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications"] = (Data("{}".utf8), 401)
        let vm = makeViewModel()
        await vm.load()
        if case let .error(err) = vm.state, case .unauthorized = err {} else {
            XCTFail("Expected .error(.unauthorized) state")
        }
    }

    func testReloadClearsAndRefetches() async {
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications"] = (
            makeNotificationsPage(ids: ["n1"], hasMore: false),
            200
        )
        let vm = makeViewModel()
        await vm.loadNextPage()
        XCTAssertEqual(vm.items.count, 1)
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications"] = (
            makeNotificationsPage(ids: ["n2", "n3"], hasMore: false),
            200
        )
        await vm.reload()
        XCTAssertEqual(vm.items.count, 2)
    }

    func testResetClearsState() async {
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications"] = (
            makeNotificationsPage(ids: ["n1"], hasMore: false),
            200
        )
        let vm = makeViewModel()
        await vm.load()
        vm.reset()
        XCTAssertTrue(vm.items.isEmpty)
        XCTAssertFalse(vm.hasMore)
        if case .idle = vm.state {} else {
            XCTFail("Expected .idle after reset")
        }
    }

    func testPaginationErrorPreservesExistingItems() async {
        // Regression: when a subsequent page fetch fails, existing items must be preserved
        // and state must be .error so the view can show an inline retry footer.
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications"] = (
            makeNotificationsPage(ids: ["n1", "n2"], hasMore: true, endCursor: "c2"),
            200
        )
        let vm = makeViewModel()
        await vm.loadNextPage()
        XCTAssertEqual(vm.items.count, 2)
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications"] = (Data("{}".utf8), 500)
        await vm.loadNextPage()
        XCTAssertEqual(vm.items.count, 2, "Existing items must survive a failed page fetch")
        if case .error = vm.state {} else {
            XCTFail("Expected .error after failed page fetch")
        }
    }
}
