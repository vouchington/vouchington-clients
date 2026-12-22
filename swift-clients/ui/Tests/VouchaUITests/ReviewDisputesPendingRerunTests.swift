import Foundation
import ViewInspector
@testable import VouchaFeatures
import VouchaLocalization
import VouchaModels
import XCTest

@MainActor
final class ReviewDisputesPendingRerunTests: NativeRouteSurfaceViewModelTestCase {
    private typealias Support = ReviewDisputesTestSupport
    private let path = "/api/v1/disputes/dispute-1"
    private let postPath = "/api/v1/disputes/dispute-1/resolution-drafts"
    private let admittedRun = "00000000-0000-7000-8000-000000000211"
    private lazy var store = ReportJudgementAdmissionStore()

    func testFailedFirstReadKeepsPendingAcrossReopenUntilTheExactRunIsRead() async throws {
        let (first, dispute) = try await loaded()
        CannedFeedURLProtocol.errors[path] = URLError(.networkConnectionLost)
        await first.rerunAI(for: dispute)
        XCTAssertEqual(first.pendingRerun(for: dispute.id)?.runId, admittedRun)

        let reopened = try makeModel()
        await reopened.loadDetail(id: dispute.id)
        XCTAssertNotNil(reopened.detailError)
        XCTAssertEqual(reopened.pendingRerun(for: dispute.id)?.runId, admittedRun)

        CannedFeedURLProtocol.errors = [:]
        CannedFeedURLProtocol.handlers[path] = (Support.envelope(Support.dispute(draftRunId: "older-run")), 200)
        await reopened.loadDetail(id: dispute.id)
        let stale = try XCTUnwrap(reopened.detailReviewDispute)
        XCTAssertFalse(reopened.canRerun(stale))
        XCTAssertEqual(reopened.aiDraftStatusKey(for: stale), ModerationAIRunStatus.active.disputeDraftKey)
        let card = try ReviewDisputeCard(viewModel: reopened, dispute: stale).inspect()
        XCTAssertNoThrow(try card.find(button: UiMessages.string(
            .nativeSwiftReviewDisputesRefreshStatus, locale: .english
        )))

        CannedFeedURLProtocol.handlers[path] = (Support.envelope(Support.dispute(draftRunId: admittedRun)), 200)
        await reopened.loadDetail(id: dispute.id)
        XCTAssertNil(reopened.pendingRerun(for: dispute.id))
        XCTAssertTrue(try reopened.canRerun(XCTUnwrap(reopened.detailReviewDispute)))
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(postPath), 1)
    }

    func testLostEnqueueResponseLocksOnlyRerunUntilATerminalChange() async throws {
        let (model, dispute) = try await loaded()
        CannedFeedURLProtocol.errors[postPath] = URLError(.networkConnectionLost)
        await model.rerunAI(for: dispute)
        CannedFeedURLProtocol.errors = [:]
        XCTAssertNotNil(model.pendingRerun(for: dispute.id))
        XCTAssertNil(model.pendingRerun(for: dispute.id)?.runId)
        XCTAssertFalse(model.canRerun(dispute))
        XCTAssertTrue(model.canApprove(dispute))
        await model.rerunAI(for: dispute)

        CannedFeedURLProtocol.handlers[path] = (Support.envelope(Support.dispute(
            aiDraftedAt: "2026-07-01T10:05:00Z", lifecycleChangeId: "change-2", draftRunId: "unknown-run"
        )), 200)
        await model.refreshAmbiguousMutation(for: dispute.id)
        XCTAssertNotNil(model.pendingRerun(for: dispute.id))
        XCTAssertEqual(model.errorMessage, .verbatim(UiMessages.string(
            .nativeSwiftReviewDisputesRerunStillProcessing, locale: .english
        )))

        CannedFeedURLProtocol.handlers[path] = (Support.envelope(Support.dispute(
            publicResponse: "Ready", approvedAt: "2026-07-01T11:00:00Z"
        )), 200)
        await model.refreshAmbiguousMutation(for: dispute.id)
        XCTAssertNil(model.pendingRerun(for: dispute.id))
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(postPath), 1)
    }

    func testCancellationDuringEnqueueStillRecordsTheAdmittedRun() async throws {
        let (model, dispute) = try await loaded()
        CannedFeedURLProtocol.suspendResponse(path: postPath)
        let rerun = Task { await model.rerunAI(for: dispute) }
        let suspended = await ModerationAppealsTestSupport.waitForSuspendedCannedFeedResponse(path: postPath)
        XCTAssertTrue(suspended)
        rerun.cancel()
        CannedFeedURLProtocol.releaseResponse(path: postPath)
        await rerun.value

        XCTAssertEqual(try makeModel().pendingRerun(for: dispute.id)?.runId, admittedRun)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 0)
    }

    func testCancellationDuringTheFirstReadKeepsPending() async throws {
        let (model, dispute) = try await loaded()
        CannedFeedURLProtocol.handlers[path] = (Support.envelope(Support.dispute(draftRunId: admittedRun)), 200)
        CannedFeedURLProtocol.suspendResponse(path: path)
        let rerun = Task { await model.rerunAI(for: dispute) }
        let suspended = await ModerationAppealsTestSupport.waitForSuspendedCannedFeedResponse(path: path)
        XCTAssertTrue(suspended)
        rerun.cancel()
        CannedFeedURLProtocol.releaseResponse(path: path)
        await rerun.value

        XCTAssertEqual(model.pendingRerun(for: dispute.id)?.runId, admittedRun)
    }

    func testPendingBelongsToTheOwningAccountOnly() async throws {
        let (model, dispute) = try await loaded()
        CannedFeedURLProtocol.errors[postPath] = URLError(.networkConnectionLost)
        await model.rerunAI(for: dispute)
        CannedFeedURLProtocol.errors = [:]

        let other = try makeModel(userId: "staff-2")
        let signedOut = try makeModel(userId: nil, isSignedIn: false)
        XCTAssertNil(other.pendingRerun(for: dispute.id))
        XCTAssertNil(signedOut.pendingRerun(for: dispute.id))
        XCTAssertNil(signedOut.aiDraftStatusKey(for: dispute))
        CannedFeedURLProtocol.handlers[path] = (Support.envelope(Support.dispute(
            status: "resolved", resolvedAt: "2026-07-01T13:00:00Z", resolutionAction: "remove"
        )), 200)
        await other.loadDetail(id: dispute.id)
        await signedOut.loadDetail(id: dispute.id)
        XCTAssertNotNil(model.pendingRerun(for: dispute.id))
    }

    private func loaded() async throws -> (ReviewDisputesViewModel, ReviewDispute) {
        CannedFeedURLProtocol.handlers["/api/v1/disputes"] = (Support.staffList([Support.dispute()]), 200)
        let model = try makeModel()
        await model.load()
        await Support.openDetails(in: model)
        CannedFeedURLProtocol.handlers[postPath] = (Support.queued, 202)
        CannedFeedURLProtocol.resetCapturedRequests()
        CannedFeedURLProtocol.handlers[path] = (Support.envelope(Support.dispute()), 200)
        return try (model, XCTUnwrap(model.disputes.first))
    }

    private func makeModel(userId: String? = "staff-1", isSignedIn: Bool = true) throws -> ReviewDisputesViewModel {
        try ReviewDisputesViewModel(
            client: makeClient(), isSignedIn: isSignedIn, isAdministrator: isSignedIn, isSiteModerator: false,
            currentUserId: userId, rerunAdmissions: store, rerunPollAttempts: 1, rerunPollDelay: {}
        )
    }
}
