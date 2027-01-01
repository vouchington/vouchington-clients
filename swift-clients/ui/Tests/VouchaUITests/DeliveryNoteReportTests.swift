import Foundation
import SwiftUI
import ViewInspector
@testable import VouchaFeatures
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
}
