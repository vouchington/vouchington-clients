import Foundation
import Observation
import SwiftUI
import ViewInspector
import VouchaDesignSystem
@testable import VouchaFeatures
import XCTest

@MainActor
final class CommunityInvitationTests: NativeRouteSurfaceViewModelTestCase {
    private let id = "6728c18b-74cf-4c2a-80bb-e7c7168c905d"
    private let preview = "/api/v1/communities/invite-previews"
    private let decision = "/api/v1/communities/invite-decisions"

    func testInvitationNotificationOpensTheRecipientRouteAndUsesProjectedNames() async throws {
        let client = try makeClient()
        let inbox = NotificationsListViewModel(client: client)
        let path = "/communities/invite/id-" + id
        let notice = try NotificationTextTestSupport.notification(
            "community_invitation", params: ["username": "ada", "community": "Makers"],
            fields: ["entity_type": "community_invitation", "target_path": path]
        )
        XCTAssertEqual(notice.entityType, .communityInvitation)
        CannedFeedURLProtocol.handlers["/api/v1/my/notifications/n1"] = (Data(), 204)
        let activated = await inbox.activate(notification: notice)
        let route = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: XCTUnwrap(activated)))
        XCTAssertEqual(CommunitySurfaceMode.mode(for: route.match), .invite(code: "id-" + id))
        let copy = try NotificationTextTestSupport.render(
            "community_invitation", params: ["username": "ada", "community": "Makers"]
        )
        XCTAssertEqual(copy.title, "ada invited you to join Makers")
        XCTAssertNil(copy.body)
        XCTAssertEqual(try NotificationTextTestSupport.render("community_invitation").title, "You've been invited!")
    }

    func testAcceptThroughPreview() async throws {
        try await decide(accept: true)
    }

    func testDeclineThroughPreview() async throws {
        try await decide(accept: false)
    }

    private func decide(accept: Bool) async throws {
        let model = try CommunityInviteRedemptionViewModel(client: makeClient(), code: "id-" + id)
        CannedFeedURLProtocol.handlers[preview] = (Data(#"{"name":"Makers"}"#.utf8), 200)
        let response = accept ? #"{"community_id":"community-1"}"# : #"{"community_id":null}"#
        CannedFeedURLProtocol.handlers[decision] = (Data(response.utf8), 200)
        await model.redeem()
        XCTAssertTrue(CannedFeedURLProtocol.capturedRequests.isEmpty)
        await model.preview()
        let view = CommunityInviteRedemptionSurface(viewModel: model)
        XCTAssertNoThrow(try view.inspect().find(text: "You’re invited to join Makers."))
        CannedFeedURLProtocol.suspendResponse(path: decision)
        defer { CannedFeedURLProtocol.releaseResponse(path: decision) }
        try view.inspect().find(button: accept ? "Redeem Invite" : "Decline").tap()
        guard await CannedFeedURLProtocol.waitForSuspendedResponse(path: decision) else {
            return XCTFail("The invitation action did not reach the decision endpoint")
        }
        let completed = expectation(description: "Invitation decision completed")
        withObservationTracking {
            _ = model.statusMessage
        } onChange: {
            completed.fulfill()
        }
        XCTAssertFalse(model.canDecide)
        await model.redeem(accept: !accept)
        CannedFeedURLProtocol.releaseResponse(path: decision)
        await fulfillment(of: [completed], timeout: 3)
        XCTAssertFalse(model.canDecide)
        await model.redeem(accept: !accept)
        let sent = CannedFeedURLProtocol.capturedRequests
        XCTAssertEqual(sent.map(\.url.path), [preview, decision])
        XCTAssertEqual(sent.map(\.method), ["POST", "POST"])
        let bodies = try sent
            .map { try JSONDecoder().decode([String: String].self, from: Data(XCTUnwrap($0.body).utf8)) }
        XCTAssertEqual(
            bodies,
            [["token": "id-" + id], ["invitation_id": id, "decision": accept ? "accept" : "decline"]]
        )
    }

    func testUnavailablePreviewOrExpiredDecisionCannotResubmit() async throws {
        let client = try makeClient()
        let malformed = CommunityInviteRedemptionViewModel(client: client, code: "id-invalid")
        await malformed.preview()
        XCTAssertTrue(malformed.unavailable)
        XCTAssertTrue(CannedFeedURLProtocol.capturedRequests.isEmpty)
        let missing = CommunityInviteRedemptionViewModel(client: client, code: "id-" + id)
        CannedFeedURLProtocol.handlers[preview] = (Data(#"{"name":null}"#.utf8), 200)
        await missing.preview()
        XCTAssertTrue(missing.unavailable)
        let model = CommunityInviteRedemptionViewModel(client: client, code: "id-" + id)
        CannedFeedURLProtocol.handlers[preview] = (Data("{}".utf8), 503)
        await model.preview()
        XCTAssertFalse(model.canDecide)
        XCTAssertNoThrow(try CommunityInviteRedemptionSurface(viewModel: model).inspect().find(button: "Try Again"))
        CannedFeedURLProtocol.handlers[preview] = (Data(#"{"name":"Makers"}"#.utf8), 200)
        CannedFeedURLProtocol.handlers[decision] = (Data("{}".utf8), 404)
        await model.preview()
        XCTAssertTrue(model.canDecide)
        await model.redeem()
        XCTAssertTrue(model.unavailable)
        XCTAssertNil(model.communityName)
        XCTAssertFalse(model.canDecide)
    }
}
