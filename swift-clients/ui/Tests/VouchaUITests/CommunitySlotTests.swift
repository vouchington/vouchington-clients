import Foundation
import Observation
import SwiftUI
import ViewInspector
@testable import VouchaAPI
@testable import VouchaFeatures
import VouchaLocalization
import VouchaTestSupport
import XCTest

@MainActor
final class CommunitySlotTests: NativeRouteSurfaceViewModelTestCase {
    private let path = "/api/v1/communities/test-community/classifier-slot"
    private let available = ApiFixtureLoader.data("web.communities.classifier-slot.default")
    private let claimed = ApiFixtureLoader.data("web.communities.classifier-slot.claim")
    private let released = ApiFixtureLoader.data("web.communities.classifier-slot.release")

    func testSlotSheetShowsCurrentUsageAndHidesActionsDuringRefresh() async throws {
        let client = try makeClient()
        let model = CommunityClassifierSlotModel(client: client, slug: "test-community")
        let control = CommunitySlotControl(client: client, slug: "test-community")
        _ = try control.inspect().find(button: uiEnglish(.extractedCommunitiesClassifierSlotTitle))
        CannedFeedURLProtocol.handlers[path] = (available, 200)
        await model.refresh()
        let sheet = CommunitySlotSheet(model: model, presented: .constant(true))
        _ = try sheet.inspect().find(text: "Your slots in use: 0 of 2")
        _ = try sheet.inspect().find(button: uiEnglish(.extractedCommunitiesClassifierSlotClaim))
        CannedFeedURLProtocol.handlers[path] = (Data("{}".utf8), 403)
        CannedFeedURLProtocol.suspendResponse(path: path)
        let refresh = Task { await model.refresh() }
        let held = await CannedFeedURLProtocol.waitForSuspendedResponse(path: path)
        XCTAssertTrue(held)
        XCTAssertNoThrow(try sheet.inspect().find(ViewType.ProgressView.self))
        XCTAssertThrowsError(try sheet.inspect().find(button: uiEnglish(.extractedCommunitiesClassifierSlotClaim)))
        await model.save(.claim)
        CannedFeedURLProtocol.releaseResponse(path: path)
        await refresh.value
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["GET", "GET"])
        _ = try sheet.inspect().find(text: uiEnglish(.extractedCommunitiesPersonalEvalsUnavailable))
        _ = try sheet.inspect().find(button: uiEnglish(.moderationPenaltyReviewsRefresh))
    }

    func testClaimAndReleaseReadCurrentPermissionsAfterEachMutation() async throws {
        let model = try CommunityClassifierSlotModel(client: makeClient(), slug: "test-community")
        CannedFeedURLProtocol.queuedHandlers[path] = [available, claimed, claimed, released, released].map {
            ($0, 200, 0)
        }
        await model.refresh()
        let sheet = CommunitySlotSheet(model: model, presented: .constant(true))
        let initial = try XCTUnwrap(model.slot)
        XCTAssertEqual(initial.status, .extractedCommunitiesClassifierSlotPaused)
        XCTAssertNil(initial.explanation)
        let controls = try sheet.controls(initial).inspect()
        _ = try controls.find(button: uiEnglish(.extractedCommunitiesClassifierSlotClaim))
        XCTAssertThrowsError(try controls.find(button: uiEnglish(.extractedCommunitiesClassifierSlotRelease)))
        await model.save(.claim)
        XCTAssertEqual(model.notice, .extractedCommunitiesClassifierSlotClaimed)
        let slot = try XCTUnwrap(model.slot)
        XCTAssertEqual(slot.status, .extractedCommunitiesClassifierSlotActive)
        try sheet.controls(slot).inspect().find(button: uiEnglish(.extractedCommunitiesClassifierSlotRelease)).tap()
        XCTAssertEqual(model.pending, .release)
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["GET", "PUT", "GET"])
        await model.save(.release)
        XCTAssertEqual(model.notice, .extractedCommunitiesClassifierSlotReleased)
        XCTAssertEqual(model.slot?.canClaim, true)
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["GET", "PUT", "GET", "DELETE", "GET"])
    }

    func testMoveOnlyFromOfferedSourceAndClearAfterCommunityArchive() async throws {
        let model = try CommunityClassifierSlotModel(client: makeClient(), slug: "test-community")
        let offered = Data("""
        {"classifier_slot":{"active":false,"owned":false,"can_claim":false,"can_release":false,
        "can_move":true,"used":1,"limit":1,"blocked_reason":"limit_reached",
        "move_sources":[{"slug":"source","name":"Source"}]}}
        """.utf8)
        CannedFeedURLProtocol.queuedHandlers[path] = [
            (offered, 200, 0), (claimed, 200, 0), (claimed, 200, 0),
            (Data("{}".utf8), 403, 0), (Data(#"{"classifier_slot":null}"#.utf8), 200, 0)
        ]
        await model.refresh()
        let slot = try XCTUnwrap(model.slot)
        XCTAssertEqual(slot.explanation, .extractedCommunitiesClassifierSlotLimit)
        await model.save(.move("other"))
        let sheet = CommunitySlotSheet(model: model, presented: .constant(true))
        let button = try sheet.controls(slot).inspect().find(ViewType.Button.self)
        try button.tap()
        XCTAssertEqual(model.pending, .move("source"))
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["GET"])
        await model.save(.move("source"))
        XCTAssertEqual(model.notice, .extractedCommunitiesClassifierSlotMoved)
        let body = try XCTUnwrap(CannedFeedURLProtocol.capturedBodies[1])
        XCTAssertEqual(
            try JSONDecoder().decode([String: String].self, from: Data(body.utf8)),
            ["from_community_slug": "source"]
        )
        await model.save(.release)
        XCTAssertNil(model.slot)
        XCTAssertNil(model.pending)
        XCTAssertEqual(model.notice, .extractedCommunitiesClassifierSlotFailed)
        XCTAssertEqual(model.readNotice, .nativeSwiftRouteSurfaceNoResults)
        await model.save(.claim)
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["GET", "PUT", "GET", "DELETE", "GET"])
    }

    func testBlockedAndUnavailableSlotsHaveNoStaleActions() async throws {
        let model = try CommunityClassifierSlotModel(client: makeClient(), slug: "test-community")
        func response(_ reason: String, owned: Bool) -> Data {
            Data("""
            {"classifier_slot":{"active":false,"owned":\(owned),"can_claim":false,"can_release":false,
            "can_move":false,"used":1,"limit":1,"blocked_reason":"\(reason)","move_sources":[]}}
            """.utf8)
        }
        CannedFeedURLProtocol.queuedHandlers[path] = [
            (response("limit_reached", owned: true), 200, 0),
            (response("membership_required", owned: true), 200, 0),
            (response("already_active", owned: false), 200, 0),
            (Data("{}".utf8), 403, 0)
        ]
        await model.refresh()
        XCTAssertEqual(model.slot?.status, .extractedCommunitiesClassifierSlotPausedAtLimit)
        await model.refresh()
        XCTAssertEqual(model.slot?.status, .extractedCommunitiesClassifierSlotPausedOwned)
        XCTAssertEqual(model.slot?.explanation, .extractedCommunitiesClassifierSlotMembership)
        await model.refresh()
        XCTAssertEqual(model.slot?.explanation, .extractedCommunitiesClassifierSlotCovered)
        await model.refresh()
        XCTAssertNil(model.slot)
        XCTAssertEqual(model.readNotice, .extractedCommunitiesPersonalEvalsUnavailable)
    }

    func testClaimKeepsItsReceiptWhenTheStatusReadFailsAndRefreshOnlyReads() async throws {
        let model = try CommunityClassifierSlotModel(client: makeClient(), slug: "test-community")
        let denied = (Data("{}".utf8), 403, 0.0)
        CannedFeedURLProtocol.queuedHandlers[path] = [
            (available, 200, 0), (claimed, 200, 0), denied, denied, (claimed, 200, 0)
        ]
        await model.refresh()
        await model.save(.claim)
        let sheet = CommunitySlotSheet(model: model, presented: .constant(true))
        let receipt = uiEnglish(.extractedCommunitiesClassifierSlotClaimed)
        let warning = uiEnglish(.extractedCommunitiesPersonalEvalsUnavailable)
        for attempt in 0 ... 1 {
            if attempt > 0 { await model.refresh() }
            _ = try sheet.inspect().find(text: receipt)
            _ = try sheet.inspect().find(text: warning)
            _ = try sheet.inspect().find(button: uiEnglish(.moderationPenaltyReviewsRefresh))
            XCTAssertThrowsError(try sheet.inspect().find(button: uiEnglish(.extractedCommunitiesClassifierSlotClaim)))
            XCTAssertNil(model.slot)
        }
        await model.refresh()
        XCTAssertThrowsError(try sheet.inspect().find(text: warning))
        _ = try sheet.inspect().find(button: uiEnglish(.extractedCommunitiesClassifierSlotRelease))
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["GET", "PUT", "GET", "GET", "GET"])
    }

    func testConflictRefreshesThenSessionChangeRemovesControls() async throws {
        let client = try makeClient()
        let model = CommunityClassifierSlotModel(client: client, slug: "test-community")
        CannedFeedURLProtocol.queuedHandlers[path] = [(available, 200, 0), (Data("{}".utf8), 409, 0), (claimed, 200, 0)]
        await model.refresh()
        await model.save(.claim)
        XCTAssertEqual(model.notice, .extractedCommunitiesClassifierSlotFailed)
        XCTAssertTrue(try XCTUnwrap(model.slot).canRelease)
        model.pending = .release
        var presented = true
        let sheet = CommunitySlotSheet(model: model, presented: Binding(get: { presented }, set: { presented = $0 }))
        let cleared = expectation(description: "Session change clears controls")
        withObservationTracking {
            _ = model.slot
        } onChange: {
            cleared.fulfill()
        }
        client.fenceSessionRequests()
        await fulfillment(of: [cleared], timeout: 3)
        XCTAssertNil(model.pending)
        XCTAssertNil(model.slot)
        XCTAssertTrue(model.sessionEnded)
        try sheet.inspect().navigationStack().callOnChange(oldValue: false, newValue: model.sessionEnded)
        XCTAssertFalse(presented)
        await model.refresh()
        await model.save(.release)
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["GET", "PUT", "GET"])
    }
}
