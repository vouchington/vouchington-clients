import Foundation
import ViewInspector
@testable import VouchaFeatures
import VouchaLocalization
import XCTest

@MainActor
final class CommunityApprovalQueueVersionTests: NativeRouteSurfaceViewModelTestCase {
    private let queuePath = "/api/v1/communities/test-community/moderation-queue"
    private let postId = "00000000-0000-7000-8000-000000000911"
    private var reviewPath: String {
        "/api/v1/communities/test-community/posts/\(postId)"
    }

    private let changed = UiMessage(.extractedCommunitiesModQueuePostChangedReviewAgain5b2e9d14)
    private let decided = UiMessage(.nativeCommunitiesPostAlreadyDecided)
    private let failed = UiMessage(.nativeSwiftCommunityStatusActionFailed)

    func testTheVersionOfTheTappedRowIsSentEvenWhenTheListReloadsMeanwhile() async throws {
        let model = try await loadedModel(version: "first")
        CannedFeedURLProtocol.suspendResponse(path: reviewPath)
        let reviewed = expectation(description: "reviewed")
        let view = CommunityApprovalQueueView(viewModel: model, onReviewed: { _ in reviewed.fulfill() })

        try view.inspect().find(viewWithAccessibilityIdentifier: "community-approval-approve-\(postId)")
            .button().tap()
        let suspended = await ModerationAppealsTestSupport.waitForSuspendedCannedFeedResponse(path: reviewPath)
        XCTAssertTrue(suspended)
        handleList(version: "second")
        await model.refresh()
        CannedFeedURLProtocol.releaseResponse(path: reviewPath)
        await fulfillment(of: [reviewed], timeout: 5)

        XCTAssertEqual(reviewBodies, [["status": "approved", "review_version": "first"]])
    }

    func testARowWithoutAVersionCannotBeReviewed() async throws {
        let model = try await loadedModel(version: nil)
        let view = CommunityApprovalQueueView(viewModel: model)

        XCTAssertTrue(try view.inspect()
            .find(viewWithAccessibilityIdentifier: "community-approval-approve-\(postId)").isDisabled())
        XCTAssertTrue(try view.inspect()
            .find(viewWithAccessibilityIdentifier: "community-approval-reject-\(postId)").isDisabled())
        let accepted = await model.approve(postId: postId, reviewVersion: nil)
        XCTAssertFalse(accepted)
        let rejected = await model.reject(postId: postId, reviewVersion: nil)
        XCTAssertFalse(rejected)
        XCTAssertTrue(reviewBodies.isEmpty)
    }

    func testAChangedPostIsSaidOnItsRowAndTheListIsReadAgain() async throws {
        let model = try await loadedModel(version: "first")
        CannedFeedURLProtocol.handlers[reviewPath] = (
            Data(#"{"code":"COMMUNITY_POST_CONTENT_CHANGED"}"#.utf8), 409
        )
        handleList(version: "second")

        let accepted = await model.approve(postId: postId, reviewVersion: "first")

        XCTAssertFalse(accepted)
        XCTAssertEqual(model.reviewErrors[postId], changed)
        XCTAssertNil(model.reviewNotice)
        XCTAssertEqual(model.pagination.items.map(\.reviewVersion), ["second"])
        XCTAssertTrue(model.reviewingPostIds.isEmpty)
    }

    func testChangedRejectionReloadsWithoutRetryingTheNewVersion() async throws {
        let model = try await loadedModel(version: "first")
        CannedFeedURLProtocol.handlers[reviewPath] = (
            Data(#"{"code":"COMMUNITY_POST_CONTENT_CHANGED"}"#.utf8), 409
        )
        handleList(version: "second")
        model.startRejection(postId: postId)
        model.setRejectionReason("Needs sources", postId: postId)

        let rejected = await model.reject(postId: postId, reviewVersion: "first")

        XCTAssertFalse(rejected)
        XCTAssertEqual(reviewBodies, [["status": "rejected", "reason": "Needs sources", "review_version": "first"]])
        XCTAssertEqual(model.reviewErrors[postId], UiMessage(.moderationRejectPostChangedNotRejected))
        XCTAssertEqual(model.pagination.items.map(\.reviewVersion), ["second"])
        XCTAssertEqual(model.rejectionDrafts[postId], "Needs sources")
    }

    func testAnAlreadyDecidedPostLeavesTheListAndIsStillExplained() async throws {
        let model = try await loadedModel(version: "first")
        CannedFeedURLProtocol.handlers[reviewPath] = (Data(#"{"code":"CONFLICT"}"#.utf8), 409)
        handleList(ids: [])

        let accepted = await model.approve(postId: postId, reviewVersion: "first")

        XCTAssertFalse(accepted)
        XCTAssertTrue(model.pagination.items.isEmpty)
        XCTAssertEqual(model.reviewNotice, CommunityApprovalReviewNotice(message: decided, unsentReason: nil))
        let view = CommunityApprovalQueueView(viewModel: model)
        XCTAssertNoThrow(try view.inspect().find(viewWithAccessibilityIdentifier: "community-approval-notice"))
    }

    func testARefusedRejectionOfADecidedPostShowsTheTypedReason() async throws {
        let model = try await loadedModel(version: "first")
        CannedFeedURLProtocol.handlers[reviewPath] = (Data(#"{"code":"CONFLICT"}"#.utf8), 409)
        handleList(ids: [])
        model.startRejection(postId: postId)
        model.setRejectionReason("Needs sources", postId: postId)

        let rejected = await model.reject(postId: postId, reviewVersion: "first")

        XCTAssertFalse(rejected)
        let view = CommunityApprovalQueueView(viewModel: model)
        let reason = try view.inspect()
            .find(viewWithAccessibilityIdentifier: "community-approval-notice-reason")
        XCTAssertEqual(try reason.text().string(), "Needs sources")
    }

    func testARefusedRejectionOfAWaitingPostKeepsItsReasonInTheForm() async throws {
        let model = try await loadedModel(version: "first")
        CannedFeedURLProtocol.handlers[reviewPath] = (Data(#"{"code":"CONFLICT"}"#.utf8), 409)
        model.startRejection(postId: postId)
        model.setRejectionReason("Needs sources", postId: postId)

        _ = await model.reject(postId: postId, reviewVersion: "first")

        XCTAssertEqual(model.rejectionDrafts[postId], "Needs sources")
        XCTAssertEqual(model.reviewErrors[postId], decided)
        XCTAssertNil(model.reviewNotice)
    }

    func testAConflictSaysThePostWasDecidedWithOrWithoutACode() async throws {
        for (body, rejects) in [
            (#"{"code":"CONFLICT"}"#, false), (#"{"code":"CONFLICT"}"#, true), ("{}", false), ("{}", true)
        ] {
            let model = try await loadedModel(version: "first")
            CannedFeedURLProtocol.handlers[reviewPath] = (Data(body.utf8), 409)

            let accepted = await review(model, rejects: rejects)

            XCTAssertFalse(accepted)
            XCTAssertEqual(model.reviewErrors[postId], decided, "\(body) \(rejects)")
        }
    }

    func testAnyOtherFailureKeepsTheGeneralText() async throws {
        for (status, rejects) in [(403, false), (422, true), (500, false)] {
            let model = try await loadedModel(version: "first")
            CannedFeedURLProtocol.handlers[reviewPath] = (Data("{}".utf8), status)

            let accepted = await review(model, rejects: rejects)

            XCTAssertFalse(accepted)
            XCTAssertEqual(model.reviewErrors[postId], failed, "\(status)")
        }
    }

    private func review(_ model: CommunityApprovalQueueViewModel, rejects: Bool) async -> Bool {
        guard rejects else { return await model.approve(postId: postId, reviewVersion: "first") }
        model.startRejection(postId: postId)
        return await model.reject(postId: postId, reviewVersion: "first")
    }

    func testAWaitingLinkPostShowsItsDestinationAsALinkOnlyWhenItMayBeOpened() async throws {
        for (address, opens) in [("https://example.com/story", true), ("http://example.com/story", false)] {
            let model = try await loadedModel(version: "first", link: address)
            let view = CommunityApprovalQueueView(viewModel: model)
            let row = try view.inspect()
                .find(viewWithAccessibilityIdentifier: "community-approval-link-\(postId)")

            XCTAssertNoThrow(try row.find(text: address))
            XCTAssertEqual((try? row.link()) != nil, opens, address)
        }
    }

    func testAPostWithoutALinkShowsNoDestination() async throws {
        let model = try await loadedModel(version: "first")
        let view = CommunityApprovalQueueView(viewModel: model)

        XCTAssertThrowsError(try view.inspect()
            .find(viewWithAccessibilityIdentifier: "community-approval-link-\(postId)"))
    }

    func testEachQueuePageIsOneRequest() async throws {
        handleList(ids: [postId], link: "https://example.com/first", nextCursor: "next")
        let model = try makeModel()
        await model.loadNextPage()
        handleList(ids: ["later"], link: "https://example.com/later")
        await model.loadNextPage()

        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.map(\.path), [queuePath, queuePath])
        XCTAssertEqual(
            model.pagination.items.map { $0.linkDestination?.text },
            ["https://example.com/first", "https://example.com/later"]
        )
    }

    func testARefreshShowsTheDestinationOfTheVersionItWillApprove() async throws {
        let model = try await loadedModel(version: "first", link: "https://example.com/first")
        handleList(version: "second", link: "https://example.com/second")

        await model.refresh()

        try await assertShownAndApproved(model, link: "https://example.com/second", version: "second")
    }

    func testAConflictReloadShowsTheDestinationOfTheNewVersion() async throws {
        let model = try await loadedModel(version: "first", link: "https://example.com/first")
        CannedFeedURLProtocol.handlers[reviewPath] = (
            Data(#"{"code":"COMMUNITY_POST_CONTENT_CHANGED"}"#.utf8), 409
        )
        handleList(version: "second", link: "https://example.com/second")
        _ = await model.approve(postId: postId, reviewVersion: "first")

        try await assertShownAndApproved(model, link: "https://example.com/second", version: "second")
        XCTAssertFalse(CannedFeedURLProtocol.capturedURLs.contains { $0.path.hasSuffix("/posts/pending") })
    }

    private func assertShownAndApproved(
        _ model: CommunityApprovalQueueViewModel,
        link: String,
        version: String
    ) async throws {
        let view = CommunityApprovalQueueView(viewModel: model)
        let row = try view.inspect().find(viewWithAccessibilityIdentifier: "community-approval-link-\(postId)")
        XCTAssertNoThrow(try row.find(text: link))
        CannedFeedURLProtocol.handlers[reviewPath] = (Data("{}".utf8), 200)
        let entry = try XCTUnwrap(model.pagination.items.first)
        _ = await model.approve(postId: postId, reviewVersion: entry.reviewVersion)
        XCTAssertEqual(reviewBodies.last, ["status": "approved", "review_version": version])
    }

    private var reviewBodies: [[String: String]] {
        CannedFeedURLProtocol.capturedRequests
            .filter { $0.url.path == reviewPath && $0.method == "PATCH" }
            .compactMap { $0.body.flatMap { try? JSONDecoder().decode([String: String].self, from: Data($0.utf8)) } }
    }

    private func makeModel() throws -> CommunityApprovalQueueViewModel {
        try CommunityApprovalQueueViewModel(client: makeClient(), slug: "test-community", canModerate: true)
    }

    private func loadedModel(version: String?, link: String? = nil) async throws -> CommunityApprovalQueueViewModel {
        CannedFeedURLProtocol.reset()
        handleList(version: version, link: link)
        let model = try makeModel()
        await model.loadNextPage()
        return model
    }

    private func handleList(
        ids: [String]? = nil,
        version: String? = "first",
        link: String? = nil,
        nextCursor: String? = nil
    ) {
        let ids = ids ?? [postId]
        let fixture = ApiFixtureLoader.data("native.communities.moderation-queue.held.default")
        var page = (try? JSONSerialization.jsonObject(with: fixture) as? [String: Any]) ?? [:]
        let template = (page["entries"] as? [[String: Any]])?.first ?? [:]
        page["entries"] = ids.map { id in
            var entry = template
            entry["id"] = id
            entry["entity_id"] = id
            entry["review_version"] = version as Any? ?? NSNull()
            entry["link_url"] = link as Any? ?? NSNull()
            return entry
        }
        if let nextCursor {
            page["page_info"] = ["end_cursor": nextCursor, "has_next_page": true, "start_cursor": NSNull()]
        }
        CannedFeedURLProtocol.handlers[queuePath] = ((try? JSONSerialization.data(withJSONObject: page)) ?? Data(), 200)
    }
}
