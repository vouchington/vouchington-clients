import Foundation
@testable import VouchaFeatures
import VouchaLocalization
import XCTest

@MainActor
final class StaffApprovalConflictTests: NativeRouteSurfaceViewModelTestCase {
    func testAppealConflictReloadsCurrentResponseWithoutApprovingAgain() async throws {
        typealias Support = ModerationAppealsTestSupport
        let path = "/api/v1/appeals/appeal-1"
        let model = try ModerationAppealsViewModel(
            client: makeClient(), isSignedIn: true, isAdministrator: true, isSiteModerator: false
        )
        CannedFeedURLProtocol.handlers[path] = (
            Support.envelope(Support.appeal(publicResponse: "  Reviewed  ")), 200
        )
        await model.loadDetail(id: "appeal-1")
        let item = try XCTUnwrap(model.appeals.first)
        CannedFeedURLProtocol.handlers[path + "/approval"] = (Data(), 409)
        CannedFeedURLProtocol.handlers[path] = (
            Support.envelope(Support.appeal(publicResponse: "Current", approvedAt: "2026-07-01T11:00:00Z")), 200
        )

        await model.approve(item)

        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["GET", "POST", "GET"])
        XCTAssertEqual(CannedFeedURLProtocol.capturedBodies[1], #"{"public_response":"  Reviewed  "}"#)
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.last?.query, "consistency=primary")
        XCTAssertEqual(model.drafts[item.id], "Current")
        XCTAssertEqual(model.errorMessage, .message(.sharedModerationApprovalConflict))
        let current = try XCTUnwrap(model.appeals.first)
        XCTAssertFalse(model.canApprove(current))
    }

    func testAppealFailedReadRequiresFreshDetailAndKeepsApprovalBlocked() async throws {
        typealias Support = ModerationAppealsTestSupport
        let path = "/api/v1/appeals/appeal-1"
        let model = try ModerationAppealsViewModel(
            client: makeClient(), isSignedIn: true, isAdministrator: true, isSiteModerator: false
        )
        CannedFeedURLProtocol.handlers[path] = (
            Support.envelope(Support.appeal(publicResponse: "  Reviewed  ")), 200
        )
        await model.loadDetail(id: "appeal-1")
        let item = try XCTUnwrap(model.appeals.first)
        CannedFeedURLProtocol.handlers[path + "/approval"] = (Data(), 409)
        CannedFeedURLProtocol.handlers[path] = (Data(), 500)

        await model.approve(item)
        XCTAssertNotNil(model.detailError)
        XCTAssertFalse(model.canApprove(item))
        await model.approve(item)
        CannedFeedURLProtocol.handlers[path] = (
            Support.envelope(Support.appeal(id: "appeal-other", publicResponse: "Wrong")), 200
        )
        await model.loadDetail(id: item.id)
        XCTAssertEqual(model.detailError, .message(.nativeSwiftModerationAppealsGenericError))
        XCTAssertFalse(model.canApprove(item))
        await model.approve(item)
        CannedFeedURLProtocol.handlers[path] = (Support.envelope(Support.appeal(publicResponse: "New")), 200)
        await model.loadDetail(id: item.id)

        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["GET", "POST", "GET", "GET", "GET"])
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.last?.query, "consistency=primary")
        XCTAssertEqual(model.drafts[item.id], "New")
        let current = try XCTUnwrap(model.appeals.first)
        XCTAssertTrue(model.canApprove(current))
    }

    func testAppealFailedSaveKeepsLocalTextAndSkipsApproval() async throws {
        typealias Support = ModerationAppealsTestSupport
        let path = "/api/v1/appeals/appeal-1"
        let model = try ModerationAppealsViewModel(
            client: makeClient(), isSignedIn: true, isAdministrator: true, isSiteModerator: false
        )
        CannedFeedURLProtocol.handlers[path] = (
            Support.envelope(Support.appeal(publicResponse: "  Reviewed  ")), 200
        )
        await model.loadDetail(id: "appeal-1")
        let item = try XCTUnwrap(model.appeals.first)
        model.setDraft("Local", for: item)
        CannedFeedURLProtocol.handlers[path] = (Data(), 409)

        await model.approve(item)

        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["GET", "PATCH"])
        XCTAssertEqual(model.drafts[item.id], "Local")
    }

    func testDisputeConflictReloadsCurrentResponseWithoutApprovingAgain() async throws {
        typealias Support = ReviewDisputesTestSupport
        let path = "/api/v1/disputes/dispute-1"
        let model = try ReviewDisputesViewModel(
            client: makeClient(), isSignedIn: true, isAdministrator: true, isSiteModerator: false
        )
        CannedFeedURLProtocol.handlers[path] = (
            Support.envelope(Support.dispute(publicResponse: "  Reviewed  ")), 200
        )
        await model.loadDetail(id: "dispute-1")
        let item = try XCTUnwrap(model.disputes.first)
        CannedFeedURLProtocol.handlers[path + "/approval"] = (Data(), 409)
        CannedFeedURLProtocol.handlers[path] = (
            Support.envelope(Support.dispute(publicResponse: "Current", approvedAt: "2026-07-01T11:00:00Z")), 200
        )

        await model.approve(item)

        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["GET", "POST", "GET"])
        XCTAssertEqual(CannedFeedURLProtocol.capturedBodies[1], #"{"public_response":"  Reviewed  "}"#)
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.last?.query, "consistency=primary")
        XCTAssertEqual(model.publicResponseDrafts[item.id], "Current")
        XCTAssertEqual(model.errorMessage, .message(.sharedModerationApprovalConflict))
        let current = try XCTUnwrap(model.disputes.first)
        XCTAssertFalse(model.canApprove(current))
    }

    func testDisputeFailedReadRequiresFreshDetailAndKeepsApprovalBlocked() async throws {
        typealias Support = ReviewDisputesTestSupport
        let path = "/api/v1/disputes/dispute-1"
        let model = try ReviewDisputesViewModel(
            client: makeClient(), isSignedIn: true, isAdministrator: true, isSiteModerator: false
        )
        CannedFeedURLProtocol.handlers[path] = (
            Support.envelope(Support.dispute(publicResponse: "  Reviewed  ")), 200
        )
        await model.loadDetail(id: "dispute-1")
        let item = try XCTUnwrap(model.disputes.first)
        CannedFeedURLProtocol.handlers[path + "/approval"] = (Data(), 409)
        CannedFeedURLProtocol.handlers[path] = (Data(), 500)

        await model.approve(item)
        XCTAssertNotNil(model.detailError)
        XCTAssertFalse(model.canApprove(item))
        await model.approve(item)
        CannedFeedURLProtocol.handlers[path] = (
            Support.envelope(Support.dispute(id: "dispute-other", publicResponse: "Wrong")), 200
        )
        await model.loadDetail(id: item.id)
        XCTAssertEqual(model.detailError, .message(.nativeSwiftReviewDisputesGenericError))
        XCTAssertFalse(model.canApprove(item))
        await model.approve(item)
        CannedFeedURLProtocol.handlers[path] = (Support.envelope(Support.dispute(publicResponse: "New")), 200)
        await model.loadDetail(id: item.id)

        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["GET", "POST", "GET", "GET", "GET"])
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.last?.query, "consistency=primary")
        XCTAssertEqual(model.publicResponseDrafts[item.id], "New")
        let current = try XCTUnwrap(model.disputes.first)
        XCTAssertTrue(model.canApprove(current))
    }

    func testDisputeFailedSaveKeepsLocalTextAndSkipsApproval() async throws {
        typealias Support = ReviewDisputesTestSupport
        let path = "/api/v1/disputes/dispute-1"
        let model = try ReviewDisputesViewModel(
            client: makeClient(), isSignedIn: true, isAdministrator: true, isSiteModerator: false
        )
        CannedFeedURLProtocol.handlers[path] = (
            Support.envelope(Support.dispute(publicResponse: "  Reviewed  ")), 200
        )
        await model.loadDetail(id: "dispute-1")
        let item = try XCTUnwrap(model.disputes.first)
        model.setPublicResponseDraft("Local", for: item)
        CannedFeedURLProtocol.handlers[path] = (Data(), 409)

        await model.approve(item)

        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["GET", "PATCH"])
        XCTAssertEqual(model.publicResponseDrafts[item.id], "Local")
    }
}
