import Foundation
import SwiftUI
import ViewInspector
@testable import VouchaFeatures
import VouchaModels
import XCTest

@MainActor
final class DeliveryNoteReportTests: NativeRouteSurfaceViewModelTestCase {
    private let path = "/api/v1/reports"
    private let first = DeliveryNote(deliveryId: "first", senderId: "sender", text: "<b>مرحبا</b>")
    private let next = DeliveryNote(deliveryId: "next", senderId: "sender", text: "A different note")

    func testOnlySubmittedDeliveryIsDisabledAndOnlyReporterCommentIsSent() async throws {
        let reports = try DeliveryNoteReports(client: makeClient())
        CannedFeedURLProtocol.handlers[path] = (Data(), 204)
        let sheet = DeliveryNoteReportSheet(note: first, reports: reports).environment(
            \.locale,
            Locale(identifier: "en")
        )
        XCTAssertNoThrow(try sheet.inspect().find(text: first.text))
        XCTAssertNoThrow(try sheet.inspect().find(text: "The note is sent with your report."))
        let accepted = await reports.submit(first, reason: "spam", comment: " My comment ", token: "challenge")
        XCTAssertTrue(accepted)
        let body = try XCTUnwrap(CannedFeedURLProtocol.capturedBodies.last ?? nil)
        XCTAssertEqual(try JSONDecoder().decode([String: String].self, from: Data(body.utf8)), [
            "entityType": "user", "entityId": "sender", "deliveryId": "first", "note": "My comment",
            "cf_turnstile_response": "challenge", "reason": "spam"
        ])
        XCTAssertTrue(reports.isReported(first))
        XCTAssertFalse(reports.isReported(next))
        let duplicate = await reports.submit(first, reason: "spam", comment: "", token: "challenge")
        XCTAssertFalse(duplicate)
        let other = await reports.submit(next, reason: "spam", comment: " ", token: "challenge")
        XCTAssertTrue(other)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 2)
        let otherBody = try XCTUnwrap(CannedFeedURLProtocol.capturedBodies.last ?? nil)
        XCTAssertNil(try JSONDecoder().decode([String: String].self, from: Data(otherBody.utf8))["note"])
    }

    func testReloadReplacesTheReportStateOnlyAfterAnAccountFence() throws {
        let client = try makeClient()
        let posts = PostsListViewModel(client: client)
        let notifications = NotificationsListViewModel(client: client)
        let original = posts.noteReports
        let other = notifications.noteReports
        posts.reset()
        notifications.reset()
        XCTAssertTrue(posts.noteReports === original)
        XCTAssertTrue(notifications.noteReports === other)
        _ = client.fenceSessionRequests()
        posts.reset()
        notifications.reset()
        XCTAssertFalse(original.isCurrent)
        XCTAssertFalse(other.isCurrent)
        XCTAssertTrue(posts.noteReports.isCurrent)
        XCTAssertTrue(notifications.noteReports.isCurrent)
    }

    func testRefusedReportRemainsAvailableButSessionChangeInvalidatesIt() async throws {
        let client = try makeClient()
        let reports = DeliveryNoteReports(client: client)
        CannedFeedURLProtocol.handlers[path] = (Data("{}".utf8), 403)
        let denied = await reports.submit(first, reason: "spam", comment: "", token: "challenge")
        XCTAssertFalse(denied)
        XCTAssertFalse(reports.isReported(first))
        XCTAssertFalse(reports.isPending(first))
        _ = client.fenceSessionRequests()
        let stale = await reports.submit(first, reason: "spam", comment: "", token: "challenge")
        XCTAssertFalse(stale)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 1)
    }

    func testInboxReportTargetsTheSenderAndDisappearsWithTheNote() async throws {
        let inbox = try NotificationsListViewModel(client: makeClient())
        let view = NotificationsListView(viewModel: inbox) { _ in XCTFail("Reporting must not open the target") }
        for showNote in [true, false] {
            CannedFeedURLProtocol.handlers["/api/v1/my/notifications"] = (NotificationTextTestSupport.pageJSON(
                kind: "rss_item_manual_send", id: first.deliveryId,
                fields: ["sent_by_id": first.senderId, "rss_feed_item_id": "r1"],
                hydration: [
                    "actors": NotificationTextTestSupport.actors(first.senderId),
                    "rss_feed_items": ["r1": ["id": "r1", "feed_name": "Daily", "snippet": "Story"]],
                    "public_texts": showNote ? [first.deliveryId: first.text] : ["other": next.text]
                ]
            ), 200)
            await inbox.reload()
            XCTAssertEqual(inbox.items.count, 1)
            if showNote {
                let action = try view.inspect().find(DeliveryNoteReportButton.self).actualView()
                XCTAssertEqual(action.note, first)
                XCTAssertTrue(action.reports === inbox.noteReports)
            } else {
                XCTAssertThrowsError(try view.inspect().find(DeliveryNoteReportButton.self))
            }
        }
    }

    func testFeedActionStaysDisabledWhileSendingAndAfterAcceptance() async throws {
        let client = try makeClient()
        let reports = DeliveryNoteReports(client: client)
        let user = try JSONDecoder().decode(PublicUser.self, from: Data(
            #"{"id":"sender","username":"alice","name":"Alice","roles":["user"]}"#.utf8
        ))
        let share = try XCTUnwrap(FeedShare(
            deliveryType: "share", sharedById: first.senderId, users: [first.senderId: user], note: first.text
        ))
        for viewer in [nil, "", first.senderId] {
            let own = FeedShareByline(share: share, deliveryId: first.deliveryId, viewerId: viewer, reports: reports)
            XCTAssertNoThrow(try own.inspect().find(text: first.text))
            XCTAssertThrowsError(try own.inspect().find(DeliveryNoteReportButton.self))
        }
        let byline = FeedShareByline(share: share, deliveryId: first.deliveryId, viewerId: "reader", reports: reports)
        XCTAssertEqual(try byline.inspect().find(DeliveryNoteReportButton.self).actualView().note, first)
        try byline.inspect().find(button: "Report").tap()
        XCTAssertEqual(reports.baseURL, client.baseURL)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 0)
        CannedFeedURLProtocol.handlers[path] = (Data(), 403)
        let refused = await reports.submit(first, reason: "spam", comment: "", token: "first challenge")
        XCTAssertFalse(refused)
        XCTAssertFalse(try byline.inspect().find(button: "Report").isDisabled())
        CannedFeedURLProtocol.handlers[path] = (Data(), 204)
        CannedFeedURLProtocol.suspendResponse(path: path)
        defer { CannedFeedURLProtocol.releaseResponse(path: path) }
        let barrier = CannedFeedURLProtocol.requestBarrier(path: path, method: "POST")
        let sending = Task { await reports.submit(first, reason: "spam", comment: "", token: "challenge") }
        defer { sending.cancel() }
        _ = try await barrier.wait()
        XCTAssertTrue(reports.isPending(first))
        XCTAssertTrue(try byline.inspect().find(button: "Report").isDisabled())
        let sheet = DeliveryNoteReportSheet(note: first, reports: reports)
        XCTAssertTrue(try sheet.inspect().find(ViewType.TextEditor.self).isDisabled())
        CannedFeedURLProtocol.releaseResponse(path: path)
        let accepted = await sending.value
        XCTAssertTrue(accepted)
        XCTAssertTrue(try byline.inspect().find(button: "Reported").isDisabled())
        _ = client.fenceSessionRequests()
        XCTAssertThrowsError(try byline.inspect().find(DeliveryNoteReportButton.self).button())
    }

    func testReportCommentEditorLimitsPastedTextWithoutSplittingEmoji() throws {
        var draft = ""
        let editor = try DeliveryNoteReportSheet.commentEditor(
            Binding(get: { draft }, set: { draft = $0 })
        ).inspect().find(ViewType.TextEditor.self)
        let limit = String(repeating: "a", count: 1_000)
        try editor.setInput(limit + "b")
        XCTAssertEqual(draft, limit)
        try editor.setInput(String(limit.dropLast()) + "🌱")
        XCTAssertEqual(draft, String(limit.dropLast()))
        try editor.setInput(String(limit.dropLast(2)) + "🌱")
        XCTAssertEqual(draft, String(limit.dropLast(2)) + "🌱")
    }

    func testSheetRequiresVerificationBeforeSending() throws {
        let reports = try DeliveryNoteReports(client: makeClient())
        let sheet = DeliveryNoteReportSheet(note: first, reports: reports)
        let toolbar = try sheet.inspect().find(ViewType.Form.self).toolbar()
        try toolbar.item(1).button().tap()
        XCTAssertTrue(CannedFeedURLProtocol.capturedRequests.isEmpty)
        try toolbar.item(0).button().tap()
    }
}
