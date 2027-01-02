import Foundation
import Observation
import SwiftUI
import ViewInspector
@testable import VouchaAPI
import VouchaCore
import VouchaDesignSystem
@testable import VouchaFeatures
import VouchaModels
import XCTest

@MainActor
final class NotificationsListActivationTests: XCTestCase {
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

    func testInboxNamesOnlyTheVisibleCommunity() async throws {
        let path = "/api/v1/my/notifications"
        for (kind, community, title) in [
            ("user_warning", "c1", "You received a warning from Builders"),
            ("user_warning", "hidden", "You received a warning"),
            ("community_ban", "c1", "You have been banned from Builders"),
            ("community_ban", "hidden", "You have been banned from a community")
        ] {
            let model = makeViewModel()
            CannedFeedURLProtocol.handlers[path] = (NotificationTextTestSupport.pageJSON(
                kind: kind, id: "n", fields: ["community_id": community],
                hydration: ["communities": NotificationTextTestSupport.community()]
            ), 200)
            await model.load()
            let rows = try NotificationsListView(viewModel: model).inspect().find(ViewType.ForEach.self)
            let card = try rows.tupleView(0).view(NotificationCard.self, 0)
            XCTAssertNoThrow(try card.find(text: title))
        }
    }

    func testUnreadBadgeKeepsNewerMutationAndPollsAtAdvertisedInterval() async {
        let vm = makeViewModel()
        let path = "/api/v1/my/notifications"
        func observation(_ count: Int, at micros: Int64, capped: Bool = false) -> Data {
            Data("""
            {"unread_count":\(count),"unread_count_capped":\(capped),
             "unread_count_observed_at_us":\(micros),"poll_interval_seconds":47}
            """.utf8)
        }
        let start: Int64 = 1_800_000_000_000_000
        CannedFeedURLProtocol.handlers[path + "/unread"] = (observation(12_345, at: start, capped: true), 200)
        CannedFeedURLProtocol.handlers[path + "/n1"] = (observation(8, at: start + 2), 200)
        CannedFeedURLProtocol.handlers[path + "/read-all"] = (observation(0, at: start + 3), 200)
        var ticks = 0
        await vm.unread.poll(client: vm.client) { duration in
            XCTAssertEqual(duration, .seconds(47))
            ticks += 1
            if ticks == 1 {
                let view = NotificationsListView(viewModel: vm)
                XCTAssertNoThrow(try view.environment(\.locale, Locale(identifier: "en")).inspect()
                    .find(text: "12,345+"))
                XCTAssertNoThrow(try view.environment(\.locale, Locale(identifier: "es")).inspect()
                    .find(text: "12.345+"))
                await vm.markRead(notificationId: "n1")
                CannedFeedURLProtocol.handlers[path + "/unread"] = (observation(9, at: start + 1), 200)
                return
            }
            XCTAssertNoThrow(try NotificationsListView(viewModel: vm).inspect().find(text: "8"))
            await vm.markAllRead()
            XCTAssertNil(vm.unread.count)
            throw CancellationError()
        }
        XCTAssertEqual(ticks, 2)
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.filter { $0.path == path + "/unread" }.count, 2)
    }

    private func makeNotification(
        id: String,
        targetPath: String?,
        readAt: Date? = nil
    ) -> VouchaNotification {
        let targetPathJSON = targetPath.map { "\"\($0)\"" } ?? "null"
        let readAtJSON = readAt.map { "\"\(ISO8601DateFormatter().string(from: $0))\"" } ?? "null"
        let json = Data("""
        {
          "id":"\(id)",
          "user_id":"u1",
          "entity_type":"post",
          "post_id":"p1",
          "rss_feed_item_id":null,
          "actor_user_id":"u2",
          "community_id":null,
          "conversation_id":null,
          "moderation_report_id":null,
          "review_dispute_id":null,
          "user_warning_id":null,"copyright_notice_id":null,"household_id":null,
          "kind":"post_removed","params":{},"sent_by_id":null,"moderation_appeal_id":null,"community_application_id":null,"copyright_notice_delivery_work_item_id":null,"top_post_id":null,
          "event_key":null,
          "target_path":\(targetPathJSON),
          "target_entity":null,
          "target_intent":null,
          "read_at":\(readAtJSON),
          "created_at":"2024-01-01T00:00:00Z",
          "updated_at":"2024-01-01T00:00:00Z",
          "pushed_at":null
        }
        """.utf8)
        let decoder = JSONDecoder()
        decoder.keyDecodingStrategy = .convertFromSnakeCase
        decoder.dateDecodingStrategy = .iso8601
        return try! decoder.decode(VouchaNotification.self, from: json)
    }

    private func makeNotificationsPage(notification: VouchaNotification) -> Data {
        let targetPathJSON = notification.targetPath.map { "\"\($0)\"" } ?? "null"
        let readAtJSON = notification.readAt.map { "\"\(ISO8601DateFormatter().string(from: $0))\"" } ?? "null"
        return Data("""
        {
          "results":[{"id":"\(notification.id)","read_at":\(readAtJSON)}],
          "page_info":{"has_next_page":false,"end_cursor":null},
          "notifications":{
            "\(notification.id)":{
              "id":"\(notification.id)",
              "user_id":"\(notification.userId)",
              "entity_type":"post",
              "post_id":"\(notification.postId ?? "")",
              "rss_feed_item_id":null,
              "actor_user_id":"\(notification.actorUserId ?? "")",
              "community_id":null,
              "conversation_id":null,
              "moderation_report_id":null,
              "review_dispute_id":null,
              "user_warning_id":null,"copyright_notice_id":null,"household_id":null,
              "kind":"post_removed","params":{},"sent_by_id":null,"moderation_appeal_id":null,"community_application_id":null,"copyright_notice_delivery_work_item_id":null,"top_post_id":null,
              "event_key":null,
              "target_path":\(targetPathJSON),
              "target_entity":null,
              "target_intent":null,
              "read_at":\(readAtJSON),
              "created_at":"2024-01-01T00:00:00Z",
              "updated_at":"2024-01-01T00:00:00Z",
              "pushed_at":null
            }
          }
        }
        """.utf8)
    }

    private func decodeNotification(_ json: String) throws -> VouchaNotification {
        let decoder = JSONDecoder()
        decoder.keyDecodingStrategy = .convertFromSnakeCase
        decoder.dateDecodingStrategy = .iso8601
        return try decoder.decode(VouchaNotification.self, from: Data(json.utf8))
    }

    func testActivateReturnsTrimmedTargetPathAndMarksRead() async {
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications/n1"] = (Data("{}".utf8), 204)
        let viewModel = makeViewModel()
        let notification = makeNotification(id: "n1", targetPath: "  /posts/p1  ")

        let targetPath = await viewModel.activate(notification: notification)

        XCTAssertEqual(targetPath, "/posts/p1")
        XCTAssertTrue(viewModel.locallyReadIds.contains("n1"))
    }

    func testActivateReturnsNilForBlankOrNilTargetPath() async {
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications/n1"] = (Data("{}".utf8), 204)
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications/n2"] = (Data("{}".utf8), 204)
        let viewModel = makeViewModel()

        let blankTarget = await viewModel.activate(notification: makeNotification(id: "n1", targetPath: "   "))
        let nilTarget = await viewModel.activate(notification: makeNotification(id: "n2", targetPath: nil))

        XCTAssertNil(blankTarget)
        XCTAssertNil(nilTarget)
        XCTAssertTrue(viewModel.locallyReadIds.contains("n1"))
        XCTAssertTrue(viewModel.locallyReadIds.contains("n2"))
    }

    func testCommunityTargetFallsBackToNotificationsInboxWithoutSidecar() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications/n-community"] = (Data("{}".utf8), 204)
        let decoder = JSONDecoder()
        decoder.keyDecodingStrategy = .convertFromSnakeCase
        decoder.dateDecodingStrategy = .iso8601
        let notification = try decoder.decode(VouchaNotification.self, from: Data(#"""
        {
          "id":"n-community","user_id":"u1","entity_type":"community_role_change",
          "community_id":null,"conversation_id":null,"moderation_report_id":null,
          "review_dispute_id":null,"user_warning_id":null,"copyright_notice_id":null,"household_id":null,"kind":"post_removed","params":{},"sent_by_id":null,"moderation_appeal_id":null,"community_application_id":null,"copyright_notice_delivery_work_item_id":null,"top_post_id":null,"event_key":null,
          "target_path":null,
          "target_entity":{"__entity_type":"community","id":"community-1"},
          "target_intent":null,"read_at":null,"created_at":"2024-01-01T00:00:00Z",
          "updated_at":"2024-01-01T00:00:00Z","pushed_at":null
        }
        """#.utf8))

        let targetPath = await makeViewModel().activate(notification: notification)

        XCTAssertEqual(targetPath, "/my/notifications")
    }

    func testCommunityTargetUsesHydratedCommunitySidecar() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications"] = (
            Data(
                #"{"results":[{"id":"n-community","read_at":"2024-01-01T00:00:00Z"}],"page_info":{"has_next_page":false,"end_cursor":null},"notifications":{"n-community":{"id":"n-community","user_id":"u1","entity_type":"community_role_change","community_id":null,"conversation_id":null,"moderation_report_id":null,"review_dispute_id":null,"user_warning_id":null,"copyright_notice_id":null,"household_id":null,"kind":"post_removed","params":{},"sent_by_id":null,"moderation_appeal_id":null,"community_application_id":null,"copyright_notice_delivery_work_item_id":null,"top_post_id":null,"event_key":null,"target_path":null,"target_entity":{"__entity_type":"community","id":"community-1"},"target_intent":null,"read_at":"2024-01-01T00:00:00Z","created_at":"2024-01-01T00:00:00Z","updated_at":"2024-01-01T00:00:00Z","pushed_at":null}},"communities":{"community-1":{"id":"community-1","slug":"builders","name":"Builders"}}}"#
                    .utf8
            ),
            200
        )
        let viewModel = makeViewModel()
        await viewModel.load()

        let targetPath = try await viewModel.activate(notification: XCTUnwrap(viewModel.items.first))

        XCTAssertEqual(targetPath, "/communities/builders")
    }

    func testNotificationsInboxIntentRoutesToInbox() async throws {
        let notification =
            try decodeNotification(
                #"{"id":"n-digest","user_id":"u1","entity_type":"community_activity_digest","community_id":null,"conversation_id":null,"moderation_report_id":null,"review_dispute_id":null,"user_warning_id":null,"copyright_notice_id":null,"household_id":null,"kind":"post_removed","params":{},"sent_by_id":null,"moderation_appeal_id":null,"community_application_id":null,"copyright_notice_delivery_work_item_id":null,"top_post_id":null,"event_key":null,"target_path":null,"target_entity":null,"target_intent":"notifications_inbox","read_at":"2024-01-01T00:00:00Z","created_at":"2024-01-01T00:00:00Z","updated_at":"2024-01-01T00:00:00Z","pushed_at":null}"#
            )

        let targetPath = await makeViewModel().activate(notification: notification)

        XCTAssertEqual(targetPath, "/my/notifications")
    }

    func testActivateRollsBackAndReturnsNilWhenMarkReadFails() async {
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications/n1"] = (Data("{}".utf8), 500)
        let viewModel = makeViewModel()

        let targetPath = await viewModel.activate(notification: makeNotification(id: "n1", targetPath: "/posts/p1"))

        XCTAssertNil(targetPath)
        XCTAssertFalse(viewModel.locallyReadIds.contains("n1"))
    }

    func testActivateReturnsTargetPathWhenAlreadyReadNotificationMarkReadFails() async {
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications/n1"] = (Data("{}".utf8), 500)
        let viewModel = makeViewModel()
        let notification = makeNotification(
            id: "n1",
            targetPath: " /posts/p1 ",
            readAt: Date(timeIntervalSince1970: 0)
        )

        let targetPath = await viewModel.activate(notification: notification)

        XCTAssertEqual(targetPath, "/posts/p1")
        XCTAssertFalse(viewModel.locallyReadIds.contains("n1"))
        XCTAssertFalse(CannedFeedURLProtocol.capturedURLs.contains { $0.path == "/api/v1/my/notifications/n1" })
    }

    func testActivateResolvesNotificationRedirectTargetPath() async {
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications/n1"] = (Data("{}".utf8), 204)
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications/n1/redirect-target"] = (
            Data(#"{"target_url":"/rss-feed-items/item-1"}"#.utf8),
            200
        )
        let viewModel = makeViewModel()
        let notification = makeNotification(
            id: "n1",
            targetPath: "/notification-redirect?notification_id=n1"
        )

        let targetPath = await viewModel.activate(notification: notification)

        XCTAssertEqual(targetPath, "/rss-feed-items/item-1")
        XCTAssertTrue(CannedFeedURLProtocol.capturedURLs.contains {
            $0.path == "/api/v1/my/notifications/n1/redirect-target"
        })
    }

    func testClaimTapMarksReadAndPresentsOnlyTheNotifiedDecision() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications"] = (
            ApiFixtureLoader.data("native.notifications.topic-claims"), 200
        )
        let model = makeViewModel()
        await model.load()
        let notice = try XCTUnwrap(model.items.first)
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications/\(notice.id)"] = (Data(), 204)
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications/unread"] = (Data("{}".utf8), 200)
        var sut = NotificationsListView(viewModel: model) { _ in XCTFail("Claim escaped the inbox") }
        var tap: (() throws -> Void)?
        let mounted = sut.on(\.inspectionDidAppear) { inspection in
            tap = {
                let rows = try inspection.find(ViewType.ForEach.self)
                let card = try rows.tupleView(0).view(NotificationCard.self, 0)
                XCTAssertEqual(try card.actualView().notification.id, notice.id)
                try card.callOnTapGesture()
            }
        }
        ViewHosting.host(view: sut)
        defer { ViewHosting.expel() }
        await fulfillment(of: [mounted], timeout: 2)
        let opened = expectation(description: "Claim decision selected")
        withObservationTracking {
            _ = model.decision
        } onChange: {
            opened.fulfill()
        }
        try XCTUnwrap(tap)()
        await fulfillment(of: [opened], timeout: 2)
        XCTAssertTrue(model.isRead(notice))
        XCTAssertEqual(model.decision?.id, "00000000-0000-7000-8000-000000000401")
        model.reset()
        XCTAssertNil(model.decision)
    }

    func testNotificationRowTapInvokesNavigationAfterActivation() async throws {
        let notification = makeNotification(id: "n1", targetPath: " /posts/p1 ")
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications"] = (
            makeNotificationsPage(notification: notification),
            200
        )
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications/n1"] = (Data("{}".utf8), 204)

        let viewModel = makeViewModel()
        await viewModel.load()

        var navigatedPath: String?
        let sut = NotificationsListView(
            viewModel: viewModel,
            onNavigateToTargetPath: { navigatedPath = $0 }
        )

        try sut.inspect().find(ViewType.View<NotificationCard>.self).callOnTapGesture()

        for _ in 0 ..< 20 {
            if navigatedPath == "/posts/p1" {
                break
            }
            try await Task.sleep(nanoseconds: 50_000_000)
        }

        XCTAssertEqual(navigatedPath, "/posts/p1")
    }

    func testInboxSettingsActionRoutesToNotificationSettings() throws {
        let viewModel = makeViewModel()
        var navigatedPath: String?
        let sut = NotificationsListView(
            viewModel: viewModel,
            onNavigateToTargetPath: { navigatedPath = $0 }
        )

        try sut.inspect().find(button: "Settings").tap()

        XCTAssertEqual(navigatedPath, "/my/notification-settings")
    }
}
