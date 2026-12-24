import Foundation
import ViewInspector
@testable import VouchaFeatures
import VouchaLocalization
import XCTest

@MainActor
final class CommunityApprovalQueueVersionTests: NativeRouteSurfaceViewModelTestCase {
    private let queuePath = "/api/v1/communities/test-community/moderation-queue"
    private let pendingPath = "/api/v1/communities/test-community/posts/pending"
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

    func testARowWithoutAVersionCannotBeApproved() async throws {
        let model = try await loadedModel(version: nil)
        let view = CommunityApprovalQueueView(viewModel: model)

        XCTAssertTrue(try view.inspect()
            .find(viewWithAccessibilityIdentifier: "community-approval-approve-\(postId)").isDisabled())
        XCTAssertFalse(try view.inspect()
            .find(viewWithAccessibilityIdentifier: "community-approval-reject-\(postId)").isDisabled())
        let accepted = await model.approve(postId: postId, reviewVersion: nil)
        XCTAssertFalse(accepted)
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

        let rejected = await model.reject(postId: postId)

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

        _ = await model.reject(postId: postId)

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
        return await model.reject(postId: postId)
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

    func testADestinationReadForAnotherVersionIsNotShown() async throws {
        handleList(version: "first", pendingVersion: "second", link: "https://example.com/other")
        let model = try makeModel()

        await model.loadNextPage()

        XCTAssertNil(try model.destination(for: XCTUnwrap(model.pagination.items.first)))
    }

    func testDestinationsAreReadFromLaterPendingPages() async throws {
        handleList(version: "first")
        CannedFeedURLProtocol.queuedHandlers[pendingPath] = [
            (CommunityApprovalTestSupport.pendingPage([.init(id: "other")], nextCursor: "next"), 200, 0),
            (CommunityApprovalTestSupport.pendingPage(
                [.init(id: postId, version: "first", link: "https://example.com/later")]
            ), 200, 0)
        ]
        let model = try makeModel()

        await model.loadNextPage()

        let entry = try XCTUnwrap(model.pagination.items.first)
        XCTAssertEqual(model.destination(for: entry)?.text, "https://example.com/later")
        let last = try XCTUnwrap(CannedFeedURLProtocol.capturedURLs.last?.query)
        XCTAssertTrue(last.contains("after=next"))
    }

    func testNoRowIsShownWhenItsDestinationCannotBeRead() async throws {
        handleList(version: "first")
        CannedFeedURLProtocol.handlers[pendingPath] = (Data("{}".utf8), 500)
        let model = try makeModel()

        await model.loadNextPage()

        XCTAssertTrue(model.pagination.items.isEmpty)
        XCTAssertNotNil(model.pagination.lastError)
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
        pendingVersion: String? = nil,
        link: String? = nil
    ) {
        let ids = ids ?? [postId]
        let fixture = ApiFixtureLoader.data("native.communities.moderation-queue.held.default")
        var page = (try? JSONSerialization.jsonObject(with: fixture) as? [String: Any]) ?? [:]
        let template = (page["entries"] as? [[String: Any]])?.first ?? [:]
        page["entries"] = ids.map { id in
            var entry = template
            entry["id"] = id
            entry["entity_id"] = id
            entry["review_version"] = version
            return entry
        }
        CannedFeedURLProtocol.handlers[queuePath] = ((try? JSONSerialization.data(withJSONObject: page)) ?? Data(), 200)
        CannedFeedURLProtocol.handlers[pendingPath] = (
            CommunityApprovalTestSupport.pendingPage(
                ids.map { .init(id: $0, version: pendingVersion ?? version ?? "none", link: link) }
            ),
            200
        )
    }
}
