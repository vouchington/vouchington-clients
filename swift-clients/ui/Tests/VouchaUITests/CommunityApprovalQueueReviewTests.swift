import Foundation
import ViewInspector
@testable import VouchaFeatures
import VouchaLocalization
import XCTest

@MainActor
final class CommunityApprovalQueueReviewTests: NativeRouteSurfaceViewModelTestCase {
    private let queuePath = "/api/v1/communities/test-community/moderation-queue"
    private let firstId = "00000000-0000-7000-8000-000000000911"
    private let secondId = "00000000-0000-7000-8000-000000000912"

    func testApproveFromARowSendsTheReviewAndReadsTheQueueAgain() async throws {
        let model = try await loadedModel()
        handle(firstId)
        CannedFeedURLProtocol.handlers[queuePath] = (queue([secondId]), 200)
        let reviewed = expectation(description: "reviewed")
        var messages: [UiMessage] = []
        let view = CommunityApprovalQueueView(viewModel: model) {
            messages.append($0)
            reviewed.fulfill()
        }

        try view.inspect().find(viewWithAccessibilityIdentifier: "community-approval-approve-\(firstId)")
            .button().tap()
        await fulfillment(of: [reviewed], timeout: 5)

        XCTAssertEqual(messages, [UiMessage(.nativeSwiftCommunityStatusApprovedPost)])
        XCTAssertEqual(reviewBodies(firstId), [["status": "approved", "review_version": version(firstId)]])
        XCTAssertEqual(queueReads, 2)
        XCTAssertEqual(model.pagination.items.map(\.id), [secondId])
        XCTAssertTrue(model.reviewingPostIds.isEmpty)
    }

    func testRejectFromARowAsksForAReasonAndSendsIt() async throws {
        let model = try await loadedModel()
        handle(firstId)
        CannedFeedURLProtocol.handlers[queuePath] = (queue([secondId]), 200)
        let reviewed = expectation(description: "reviewed")
        var messages: [UiMessage] = []
        let view = CommunityApprovalQueueView(viewModel: model) {
            messages.append($0)
            reviewed.fulfill()
        }

        try view.inspect().find(viewWithAccessibilityIdentifier: "community-approval-reject-\(firstId)")
            .button().tap()
        XCTAssertTrue(reviewBodies(firstId).isEmpty)
        try view.inspect().find(viewWithAccessibilityIdentifier: "community-approval-reason-\(firstId)")
            .textField().setInput("  Needs sources ")
        try view.inspect().find(viewWithAccessibilityIdentifier: "community-approval-confirm-reject-\(firstId)")
            .button().tap()
        await fulfillment(of: [reviewed], timeout: 5)

        XCTAssertEqual(messages, [UiMessage(.nativeSwiftCommunityStatusRejectedPost)])
        XCTAssertEqual(
            reviewBodies(firstId),
            [["status": "rejected", "reason": "Needs sources", "review_version": version(firstId)]]
        )
        XCTAssertEqual(queueReads, 2)
        XCTAssertNil(model.rejectionDrafts[firstId])
    }

    func testRejectionReasonStaysWithItsOwnPost() async throws {
        let model = try await loadedModel()
        handle(secondId)
        model.startRejection(postId: firstId)
        model.setRejectionReason("About the first", postId: firstId)
        model.startRejection(postId: secondId)

        XCTAssertEqual(model.rejectionDrafts[secondId], "")
        let rejected = await model.reject(postId: secondId, reviewVersion: version(secondId))

        XCTAssertTrue(rejected)
        XCTAssertEqual(
            reviewBodies(secondId),
            [["status": "rejected", "reason": "", "review_version": version(secondId)]]
        )
        XCTAssertEqual(model.rejectionDrafts, [firstId: "About the first"])
    }

    func testCancellingARejectionDiscardsItsReason() async throws {
        let model = try await loadedModel()
        let view = CommunityApprovalQueueView(viewModel: model)
        model.startRejection(postId: firstId)
        model.setRejectionReason("Draft", postId: firstId)

        try view.inspect().find(viewWithAccessibilityIdentifier: "community-approval-cancel-reject-\(firstId)")
            .button().tap()

        XCTAssertTrue(model.rejectionDrafts.isEmpty)
        model.setRejectionReason("Late keystroke", postId: firstId)
        XCTAssertTrue(model.rejectionDrafts.isEmpty)
    }

    func testRejectionReasonStopsAtTheServerLimit() async throws {
        let model = try await loadedModel()
        model.startRejection(postId: firstId)

        model.setRejectionReason(String(repeating: "a", count: 999) + "🙂", postId: firstId)

        XCTAssertEqual(model.rejectionDrafts[firstId], String(repeating: "a", count: 999))
    }

    func testFailedReviewKeepsThePostAndItsReasonAndShowsTheErrorOnThatRow() async throws {
        let model = try await loadedModel()
        handle(firstId, status: 422)
        model.startRejection(postId: firstId)
        model.setRejectionReason("Needs sources", postId: firstId)

        let rejected = await model.reject(postId: firstId, reviewVersion: version(firstId))

        XCTAssertFalse(rejected)
        XCTAssertEqual(model.pagination.items.map(\.id), [firstId, secondId])
        XCTAssertEqual(model.rejectionDrafts[firstId], "Needs sources")
        XCTAssertTrue(model.reviewingPostIds.isEmpty)
        XCTAssertEqual(queueReads, 1)
        let view = CommunityApprovalQueueView(viewModel: model)
        let error = try view.inspect()
            .find(viewWithAccessibilityIdentifier: "community-approval-error-\(firstId)")
        XCTAssertEqual(try error.text().string(), "Community action failed.")
        XCTAssertThrowsError(try view.inspect()
            .find(viewWithAccessibilityIdentifier: "community-approval-error-\(secondId)"))

        handle(firstId)
        let retried = await model.reject(postId: firstId, reviewVersion: version(firstId))
        XCTAssertTrue(retried)
        XCTAssertNil(model.reviewErrors[firstId])
    }

    func testNoSecondReviewOfAPostWhileOneIsRunning() async throws {
        let model = try await loadedModel()
        handle(firstId)
        CannedFeedURLProtocol.suspendResponse(path: reviewPath(firstId))
        let first = Task { await model.approve(postId: firstId, reviewVersion: self.version(firstId)) }
        let suspended = await ModerationAppealsTestSupport
            .waitForSuspendedCannedFeedResponse(path: reviewPath(firstId))
        XCTAssertTrue(suspended)

        let second = await model.reject(postId: firstId, reviewVersion: version(firstId))
        let view = CommunityApprovalQueueView(viewModel: model)

        XCTAssertFalse(second)
        XCTAssertEqual(reviewBodies(firstId).count, 1)
        XCTAssertTrue(try view.inspect()
            .find(viewWithAccessibilityIdentifier: "community-approval-approve-\(firstId)").isDisabled())
        XCTAssertTrue(try view.inspect()
            .find(viewWithAccessibilityIdentifier: "community-approval-reject-\(firstId)").isDisabled())
        XCTAssertFalse(try view.inspect()
            .find(viewWithAccessibilityIdentifier: "community-approval-approve-\(secondId)").isDisabled())

        CannedFeedURLProtocol.releaseResponse(path: reviewPath(firstId))
        let accepted = await first.value
        XCTAssertTrue(accepted)
    }

    func testAnswerArrivingAfterAccessIsLostIsIgnored() async throws {
        for status in [200, 422] {
            let model = try await loadedModel()
            handle(firstId, status: status)
            CannedFeedURLProtocol.suspendResponse(path: reviewPath(firstId))
            let review = Task { await model.approve(postId: firstId, reviewVersion: self.version(firstId)) }
            let suspended = await ModerationAppealsTestSupport
                .waitForSuspendedCannedFeedResponse(path: reviewPath(firstId))
            XCTAssertTrue(suspended)
            let reads = queueReads

            model.denyAccess()
            CannedFeedURLProtocol.releaseResponse(path: reviewPath(firstId))
            let accepted = await review.value

            XCTAssertFalse(accepted)
            XCTAssertTrue(model.reviewErrors.isEmpty)
            XCTAssertEqual(queueReads, reads)
        }
    }

    func testNoSuccessIsReportedWhenTheRereadShowsAccessIsLost() async throws {
        let model = try await loadedModel()
        handle(firstId)
        CannedFeedURLProtocol.handlers[queuePath] = (queue([], viewerTier: "member"), 200)

        let accepted = await model.approve(postId: firstId, reviewVersion: version(firstId))

        XCTAssertFalse(accepted)
        XCTAssertFalse(model.canModerate)
    }

    func testPlatformStaffSendTheReasonCodesTheServerRequires() async throws {
        let model = try await loadedModel(isStaff: true)
        handle(firstId)
        handle(secondId)

        _ = await model.approve(postId: firstId, reviewVersion: version(firstId))
        model.startRejection(postId: secondId)
        model.setRejectionReason("Spam", postId: secondId)
        _ = await model.reject(postId: secondId, reviewVersion: version(secondId))

        XCTAssertEqual(reviewBodies(firstId), [[
            "status": "approved", "reason_code": "staff_approved", "review_version": version(firstId)
        ]])
        XCTAssertEqual(reviewBodies(secondId), [[
            "status": "rejected", "reason_code": "staff_rejected", "private_note": "Spam"
        ]])
    }

    func testPlatformStaffRejectingWithNoNoteSendOnlyTheReasonCode() async throws {
        let model = try await loadedModel(isStaff: true)
        handle(firstId)
        model.startRejection(postId: firstId)
        model.setRejectionReason("  ", postId: firstId)

        _ = await model.reject(postId: firstId, reviewVersion: version(firstId))

        XCTAssertEqual(reviewBodies(firstId), [["status": "rejected", "reason_code": "staff_rejected"]])
    }

    func testTheRejectionFieldTellsPlatformStaffThatTheirTextIsPrivate() async throws {
        for (isStaff, label) in [(true, "Private note (the author does not see it)"), (false, "Reject reason")] {
            let model = try await loadedModel(isStaff: isStaff)
            model.startRejection(postId: firstId)
            let field = try CommunityApprovalQueueView(viewModel: model).inspect()
                .find(viewWithAccessibilityIdentifier: "community-approval-reason-\(firstId)").textField()

            XCTAssertEqual(try field.labelView().text().string(), label, "\(isStaff)")
        }
    }

    func testOnlyTheWaitingPostsRejectionFormExplainsWhoSeesTheReason() async throws {
        let data = ApiFixtureLoader.data("native.communities.moderation-queue.waiting")
        let model = try await loadedModel(data)
        let waiting = try XCTUnwrap(model.pagination.items.first?.reviewablePostId)
        let held = try XCTUnwrap(model.pagination.items.last?.reviewablePostId)
        XCTAssertNotEqual(waiting, held)
        let view = CommunityApprovalQueueView(viewModel: model)
        let notice = "The author will see this reason on the rejected post."
        XCTAssertThrowsError(try view.inspect().find(text: notice))

        try view.inspect().find(viewWithAccessibilityIdentifier: "community-approval-reject-\(held)").button().tap()
        XCTAssertThrowsError(try view.inspect().find(text: notice))
        try view.inspect().find(viewWithAccessibilityIdentifier: "community-approval-reject-\(waiting)").button().tap()
        XCTAssertNoThrow(try view.inspect().find(text: notice))
        model.cancelRejection(postId: waiting)
        XCTAssertThrowsError(try view.inspect().find(text: notice))
    }

    func testStaffPrivateNoteNeverShowsAuthorDisclosureEvenForAWaitingPost() async throws {
        let data = ApiFixtureLoader.data("native.communities.moderation-queue.waiting")
        let model = try await loadedModel(data, isStaff: true)
        try model.startRejection(postId: XCTUnwrap(model.pagination.items.first?.reviewablePostId))
        let view = CommunityApprovalQueueView(viewModel: model)
        XCTAssertNoThrow(try view.inspect().find(text: "Private note (the author does not see it)"))
        XCTAssertThrowsError(try view.inspect().find(text: "The author will see this reason on the rejected post."))
    }

    func testHiddenReasonOnANonHeldPostDoesNotPromiseAuthorVisibility() async throws {
        let model = try await loadedModel(queue([firstId]) {
            $0["automod_hold"] = NSNull()
            $0["author_sees_rejection_reason"] = false
        })
        model.startRejection(postId: firstId)
        let view = CommunityApprovalQueueView(viewModel: model)
        XCTAssertNoThrow(try view.inspect()
            .find(viewWithAccessibilityIdentifier: "community-approval-reason-\(firstId)"))
        XCTAssertThrowsError(try view.inspect().find(text: "The author will see this reason on the rejected post."))
    }

    func testPostIdIsTheEntityOfAPostEntry() async throws {
        let model = try await loadedModel(queue([firstId]))
        XCTAssertEqual(model.pagination.items.first?.reviewablePostId, firstId)

        let other = try await loadedModel(queue([firstId]) { $0["entity_type"] = "comment" })
        XCTAssertNil(other.pagination.items.first?.reviewablePostId)
        let view = CommunityApprovalQueueView(viewModel: other)
        XCTAssertThrowsError(try view.inspect().find(button: "Approve"))
        XCTAssertThrowsError(try view.inspect().find(button: "Reject"))
    }

    private func version(_ postId: String) -> String {
        CommunityApprovalTestSupport.version(postId)
    }

    private var queueReads: Int {
        CannedFeedURLProtocol.capturedURLs.filter { $0.path == queuePath }.count
    }

    private func reviewPath(_ postId: String) -> String {
        "/api/v1/communities/test-community/posts/\(postId)"
    }

    private func handle(_ postId: String, status: Int = 200) {
        CannedFeedURLProtocol.handlers[reviewPath(postId)] = (Data("{}".utf8), status)
    }

    private func reviewBodies(_ postId: String) -> [[String: String]] {
        CannedFeedURLProtocol.capturedRequests
            .filter { $0.url.path == reviewPath(postId) && $0.method == "PATCH" }
            .compactMap { $0.body.flatMap { try? JSONDecoder().decode([String: String].self, from: Data($0.utf8)) } }
    }

    private func loadedModel(
        _ data: Data? = nil,
        isStaff: Bool = false
    ) async throws -> CommunityApprovalQueueViewModel {
        CannedFeedURLProtocol.reset()
        CannedFeedURLProtocol.handlers[queuePath] = (data ?? queue([firstId, secondId]), 200)
        let model = try CommunityApprovalQueueViewModel(
            client: makeClient(), slug: "test-community", canModerate: true, isStaff: isStaff
        )
        await model.loadNextPage()
        return model
    }

    private func queue(
        _ ids: [String],
        viewerTier: String = "moderator",
        change: (inout [String: Any]) -> Void = { _ in }
    ) -> Data {
        let fixture = ApiFixtureLoader.data("native.communities.moderation-queue.held.default")
        guard var page = try? JSONSerialization.jsonObject(with: fixture) as? [String: Any],
              let template = (page["entries"] as? [[String: Any]])?.first else { return Data() }
        page["entries"] = ids.map { id in
            var entry = template
            entry["id"] = id
            entry["entity_id"] = id
            entry["review_version"] = version(id)
            change(&entry)
            return entry
        }
        page["viewer_tier"] = viewerTier
        return (try? JSONSerialization.data(withJSONObject: page)) ?? Data()
    }
}
