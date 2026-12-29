import Foundation
import ViewInspector
import VouchaAPI
import VouchaCore
import VouchaDesignSystem
@testable import VouchaFeatures
import VouchaLocalization
import VouchaModels
import XCTest

/// Community review notices and controls for authors and moderators.
@MainActor
final class NativeCommunityReviewTests: XCTestCase {
    private let postPath = "/api/v1/posts/root-1"
    private let descendantsPath = "/api/v1/posts/root-1/descendants"

    override func setUp() {
        super.setUp()
        CannedFeedURLProtocol.reset()
    }

    override func tearDown() {
        CannedFeedURLProtocol.reset()
        super.tearDown()
    }

    func testAnUnpublishedPostLoadsWithoutItsRefusedDiscussion() async throws {
        for state in ["pending_approval", "automod_held", "a_later_state"] {
            serveDetail(state: state)
            CannedFeedURLProtocol.handlers[descendantsPath] = (Data("{}".utf8), 404)

            let viewModel = try makeViewModel()
            await viewModel.loadThread()

            XCTAssertEqual(viewModel.communityReviewState?.rawValue, state)
            XCTAssertEqual(viewModel.rootPost?.id, "root-1")
            XCTAssertTrue(viewModel.commentTree.isEmpty)
            XCTAssertTrue(isLoaded(viewModel.threadState), state)
        }
    }

    func testAPermalinkIntoAnUnpublishedPostShowsThePostAlone() async throws {
        serveDetail(state: "automod_held")
        CannedFeedURLProtocol.handlers[descendantsPath] = (Data("{}".utf8), 404)
        CannedFeedURLProtocol.handlers["/api/v1/posts/comment-a/ancestors"] = (Data("{}".utf8), 404)

        let viewModel = try makeViewModel()
        await viewModel.loadPermalink(targetCommentId: "comment-a")

        XCTAssertEqual(viewModel.rootPost?.id, "root-1")
        XCTAssertTrue(isLoaded(viewModel.threadState))
        XCTAssertTrue(isLoaded(viewModel.focusedState))
        XCTAssertTrue(isLoaded(viewModel.ancestorState))
    }

    func testAPublishedPostWithoutTheFieldKeepsItsDiscussion() async throws {
        serveDetail(state: nil)
        CannedFeedURLProtocol.handlers[descendantsPath] = (descendants, 200)

        let viewModel = try makeViewModel()
        await viewModel.loadThread()

        XCTAssertNil(viewModel.communityReviewState)
        XCTAssertEqual(viewModel.commentTree.map(\.post.id), ["comment-a"])
    }

    func testAnEditThatLeavesThePostWaitingKeepsItsState() async throws {
        queueEdit(reread: (detail(state: "pending_approval", markdown: "Edited"), 200, 0))

        let viewModel = try await loadedUnpublishedViewModel()
        await viewModel.edit(postId: "root-1", markdown: "Edited")

        XCTAssertEqual(viewModel.communityReviewState, CommunityReviewState(rawValue: "pending_approval"))
        XCTAssertEqual(viewModel.rootPost?.markdown, "Edited")
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(postPath), 3)
    }

    func testAnEditThatPublishesThePostBringsItsDiscussionBack() async throws {
        queueEdit(reread: (detail(state: nil, markdown: "Edited"), 200, 0))

        let viewModel = try await loadedUnpublishedViewModel()
        CannedFeedURLProtocol.handlers[descendantsPath] = (descendants, 200)
        await viewModel.edit(postId: "root-1", markdown: "Edited")

        XCTAssertNil(viewModel.communityReviewState)
        XCTAssertEqual(viewModel.rootPost?.markdown, "Edited")
        XCTAssertEqual(viewModel.commentTree.map(\.post.id), ["comment-a"])
    }

    func testAFailedDiscussionLoadKeepsThePublishedPostAndOffersARetry() async throws {
        queueEdit(reread: (detail(state: nil, markdown: "Edited"), 200, 0))

        let viewModel = try await loadedUnpublishedViewModel()
        CannedFeedURLProtocol.handlers[descendantsPath] = (Data("{}".utf8), 500)
        await viewModel.edit(postId: "root-1", markdown: "Edited")

        XCTAssertEqual(viewModel.rootPost?.markdown, "Edited")
        XCTAssertNotNil(viewModel.descendantPagination.lastError)

        CannedFeedURLProtocol.handlers[descendantsPath] = (descendants, 200)
        await viewModel.loadMoreDescendants()

        XCTAssertEqual(viewModel.commentTree.map(\.post.id), ["comment-a"])
    }

    func testAnEditThatHoldsAPublishedPostHidesItsDiscussion() async throws {
        CannedFeedURLProtocol.queuedHandlers[postPath] = [
            (detail(state: nil), 200, 0),
            (patched, 200, 0),
            (detail(state: "automod_held", markdown: "Edited"), 200, 0)
        ]
        CannedFeedURLProtocol.handlers[descendantsPath] = (descendants, 200)

        let viewModel = try makeViewModel()
        await viewModel.loadThread()
        await viewModel.edit(postId: "root-1", markdown: "Edited")

        XCTAssertEqual(viewModel.communityReviewState, .automodHeld)
        XCTAssertTrue(viewModel.commentTree.isEmpty)
    }

    func testAPostRemovedAfterAnEditLeavesTheScreen() async throws {
        queueEdit(reread: (Data("{}".utf8), 404, 0))

        let viewModel = try await loadedUnpublishedViewModel()
        await viewModel.edit(postId: "root-1", markdown: "Edited")

        XCTAssertNil(viewModel.rootPost)
        XCTAssertNil(viewModel.communityReviewState)
        guard case .error(.notFound) = viewModel.threadState else {
            return XCTFail("Expected the removed post to report not found")
        }
        XCTAssertTrue(isLoaded(viewModel.mutationState))
    }

    func testAFailedSecondReadKeepsTheSavedEdit() async throws {
        queueEdit(reread: (Data("{}".utf8), 500, 0))

        let viewModel = try await loadedUnpublishedViewModel()
        await viewModel.edit(postId: "root-1", markdown: "Edited")

        XCTAssertEqual(viewModel.rootPost?.markdown, "Edited")
        XCTAssertEqual(viewModel.communityReviewState, CommunityReviewState(rawValue: "pending_approval"))
        XCTAssertTrue(isLoaded(viewModel.threadState))
        XCTAssertTrue(isLoaded(viewModel.mutationState))
    }

    func testCommunityRemovalReadsThePostBeforeAnotherDelete() async throws {
        let removed = post(markdown: "Body", removed: true)
        CannedFeedURLProtocol.queuedHandlers[postPath] = [
            (detail(state: nil), 200, 0),
            (ApiFixtureLoader.data("native.moderation.delete-post.removed-from-community"), 200, 0),
            (Data("{\"post\": \(removed)}".utf8), 200, 0),
            (ApiFixtureLoader.data("native.moderation.delete-post.deleted"), 200, 0),
            (Data("{}".utf8), 404, 0)
        ]
        CannedFeedURLProtocol.handlers[descendantsPath] = (descendants, 200)
        let model = try makeViewModel()
        await model.loadThread()
        await model.delete(postId: "root-1")
        XCTAssertEqual(model.deletionMessage, .sharedPostDeletionRemoved)
        await model.delete(postId: "root-1")
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(postPath), 3)
        await model.delete(postId: "root-1", expectedRemoved: true)
        let urls = CannedFeedURLProtocol.capturedURLs.filter { $0.path == postPath }
        XCTAssertEqual(urls.compactMap(\.query), ["expected_removed=true"])
    }

    func testDeletingAnUnpublishedPostRemovesItWithoutReadingItAgain() async throws {
        CannedFeedURLProtocol.queuedHandlers[postPath] = [
            (detail(state: "pending_approval"), 200, 0),
            (ApiFixtureLoader.data("native.moderation.delete-post.deleted"), 200, 0)
        ]
        CannedFeedURLProtocol.handlers[descendantsPath] = (Data("{}".utf8), 404)

        let viewModel = try makeViewModel()
        await viewModel.loadThread()
        await viewModel.delete(postId: "root-1")

        XCTAssertNil(viewModel.rootPost)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(postPath), 2)
    }

    func testALoadStartedDuringTheSecondReadWins() async throws {
        queueEdit(reread: (detail(state: nil), 200, 0))
        CannedFeedURLProtocol.queuedHandlers[postPath]?.append(
            (detail(state: "automod_held", markdown: "Newer"), 200, 0)
        )
        let viewModel = try await loadedUnpublishedViewModel()

        CannedFeedURLProtocol.suspendResponse(path: postPath)
        let edit = Task { await viewModel.edit(postId: "root-1", markdown: "Edited") }
        let saving = await CannedFeedURLProtocol.waitForSuspendedResponse(path: postPath)
        XCTAssertTrue(saving)
        CannedFeedURLProtocol.releaseResponse(path: postPath)
        CannedFeedURLProtocol.suspendResponse(path: postPath)
        let rereading = await CannedFeedURLProtocol.waitForSuspendedResponse(path: postPath)
        XCTAssertTrue(rereading)
        let load = Task { await viewModel.loadThread() }
        let loading = await CannedFeedURLProtocol.waitForSuspendedResponse(path: postPath, minimumCount: 2)
        XCTAssertTrue(loading)
        CannedFeedURLProtocol.releaseNewestResponse(path: postPath)
        await load.value
        CannedFeedURLProtocol.releaseOldestResponse(path: postPath)
        await edit.value

        XCTAssertEqual(viewModel.communityReviewState, .automodHeld)
        XCTAssertEqual(viewModel.rootPost?.markdown, "Newer")
    }

    func testALoadThatReadThePostBeforeTheSaveIsReplaced() async throws {
        queueEdit(reread: (detail(state: "pending_approval"), 200, 0))
        CannedFeedURLProtocol.queuedHandlers[postPath]?.append(
            (detail(state: "pending_approval", markdown: "Edited"), 200, 0)
        )
        let viewModel = try await loadedUnpublishedViewModel()

        CannedFeedURLProtocol.suspendResponse(path: postPath)
        let edit = Task { await viewModel.edit(postId: "root-1", markdown: "Edited") }
        let saving = await CannedFeedURLProtocol.waitForSuspendedResponse(path: postPath)
        XCTAssertTrue(saving)
        let load = Task { await viewModel.loadThread() }
        let loading = await CannedFeedURLProtocol.waitForSuspendedResponse(path: postPath, minimumCount: 2)
        XCTAssertTrue(loading)
        CannedFeedURLProtocol.releaseOldestResponse(path: postPath)
        let reloading = await CannedFeedURLProtocol.waitForSuspendedResponse(path: postPath, minimumCount: 2)
        XCTAssertTrue(reloading)
        CannedFeedURLProtocol.releaseOldestResponse(path: postPath)
        await load.value
        CannedFeedURLProtocol.releaseOldestResponse(path: postPath)
        await edit.value

        XCTAssertEqual(viewModel.rootPost?.markdown, "Edited")
        XCTAssertTrue(isLoaded(viewModel.threadState))
    }

    func testOnlyEditAndDeleteRemainOnAnUnpublishedPost() async throws {
        for (name, title) in ["pending-approval": "Waiting for approval", "automod-held": "Held by automod"] {
            CannedFeedURLProtocol.handlers[postPath] = (
                ApiFixtureLoader.data("native.posts.author-community-review.\(name)"), 200
            )
            CannedFeedURLProtocol.handlers[descendantsPath] = (Data("{}".utf8), 404)
            let surface = try makeSurface()
            await surface.viewModel.loadThread()

            let view = try surface.inspect()
            XCTAssertNoThrow(try view.find(text: title), name)
            XCTAssertNoThrow(try view.find(button: "Edit"), name)
            XCTAssertNoThrow(try view.find(button: "Delete"), name)
            for hidden in ["Reply", "Quote", "Save"] {
                XCTAssertThrowsError(try view.find(button: hidden), hidden)
            }
            XCTAssertThrowsError(try view.find(text: "Comments"))
            XCTAssertThrowsError(try view.find(VoteControls.self))
        }
    }

    func testRemovedAndRejectedCommunityPostsAreReadOnlyEvenWithStalePermissions() async throws {
        for (fixture, viewer, title) in [
            ("native.posts.author-community-review.community-rejected", "user-1", "Rejected by this community"),
            ("native.posts.moderator-removed-community-post", "moderator", "Removed from this community")
        ] {
            var detail = try XCTUnwrap(JSONSerialization.jsonObject(
                with: ApiFixtureLoader.data(fixture)
            ) as? [String: Any])
            var post = try XCTUnwrap(detail["post"] as? [String: Any])
            post["can_edit_content"] = true
            post["can_delete"] = true
            post["can_lock"] = true
            detail["post"] = post
            CannedFeedURLProtocol.handlers[postPath] = try (JSONSerialization.data(withJSONObject: detail), 200)
            let surface = try makeSurface(viewer: viewer)
            await surface.viewModel.loadThread()

            let view = try surface.inspect()
            XCTAssertNoThrow(try view.find(text: title))
            if let reason = detail["community_rejection_reason"] as? String {
                XCTAssertNoThrow(try view.find(text: "Reason from moderator:"))
                XCTAssertNoThrow(try view.find(text: reason))
            } else {
                XCTAssertThrowsError(try view.find(text: "Reason from moderator:"))
            }
            for action in ["Edit", "Delete", "Lock", "Report", "Save", "Reply", "Quote"] {
                XCTAssertThrowsError(try view.find(button: action), action)
            }
            XCTAssertThrowsError(try view.find(VoteControls.self))
            XCTAssertThrowsError(try view.find(text: "Comments"))
            XCTAssertThrowsError(try view.find(ExperienceSeriesPanel.self))
        }
    }

    func testStaleActionsCannotWriteToAReadOnlyCommunityPost() async throws {
        serveDetail(state: "community_removed")
        let model = try makeViewModel()
        await model.loadThread()
        await model.vote(postId: "root-1", choice: .like)
        await model.edit(postId: "root-1", markdown: "stale edit")
        await model.delete(postId: "root-1")
        XCTAssertNil(model.voteChoicesByPostId["root-1"])
        XCTAssertEqual(model.rootPost?.id, "root-1")
        XCTAssertTrue(CannedFeedURLProtocol.capturedMethods.allSatisfy { $0 == "GET" })
    }

    func testModeratorReasonIsLiteralAndClearsWhenPostReturnsToTheQueue() async throws {
        let reason = "  **bold** [link](https://example.org)  "
        var object = try XCTUnwrap(JSONSerialization.jsonObject(
            with: detail(state: "community_removed")
        ) as? [String: Any])
        object["community_rejection_reason"] = reason
        CannedFeedURLProtocol.handlers[postPath] = try (JSONSerialization.data(withJSONObject: object), 200)
        let surface = try makeSurface(viewer: "moderator")
        await surface.viewModel.loadThread()
        XCTAssertNoThrow(try surface.inspect().find(text: reason))

        serveDetail(state: "pending_approval")
        await surface.viewModel.loadThread()
        XCTAssertThrowsError(try surface.inspect().find(text: reason))
        XCTAssertThrowsError(try surface.inspect().find(text: "Reason from moderator:"))
    }

    func testBlankModeratorReasonOmitsTheLabel() throws {
        let notice = NativeCommunityReviewNotice(state: .communityRejected, reason: " \n\t ")
        let view = try notice.inspect()
        XCTAssertNoThrow(try view.find(text: "Rejected by this community"))
        XCTAssertThrowsError(try view.find(text: "Reason from moderator:"))
    }

    func testRemovedAndRejectedPostTagPagesOfferNoAddFormOrVotes() async throws {
        for state in ["community_removed", "community_rejected"] {
            serveDetail(state: state)
            CannedFeedURLProtocol.handlers["/api/v1/entity-relations/post/root-1/category/topic"] = (relations, 200)
            let client = try makeClient()
            let match = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/discussion/root-1/tags/topic")).match
            let surface = NativeTagManagementSurface(
                client: client, routeMatch: match,
                subjectKind: .post, isSignedIn: true, showSignIn: {}
            )
            let model = NativeTagManagementViewModel(
                client: client, routeMatch: match, subjectKind: .post
            )
            await model.load()
            XCTAssertNoThrow(try surface.currentTags(viewModel: model).inspect().find(text: "Swift"))
            XCTAssertThrowsError(try surface.currentTags(viewModel: model).inspect().find(ViewType.Menu.self))
            XCTAssertThrowsError(try surface.addTagForm(viewModel: model).inspect().find(NativeTagSearchForm.self))
            await model.addSelectedResult(id: "another-topic")
            await model.vote(relationId: "relation-1", choice: .confirm)
            XCTAssertTrue(CannedFeedURLProtocol.capturedMethods.allSatisfy { $0 == "GET" })
        }
    }

    func testAnUnknownStateReadsAsWaitingForApproval() {
        let keys = NativeCommunityReviewNotice.textKeys(for: CommunityReviewState(rawValue: "a_later_state"))
        XCTAssertEqual(keys.title, .moderationNoticesCommunityPendingApprovalTitle)
        XCTAssertEqual(keys.description, .moderationNoticesCommunityPendingApprovalDescription)
    }

    func testAPublishedPostStillOffersThoseActions() async throws {
        serveDetail(state: nil)
        CannedFeedURLProtocol.handlers[descendantsPath] = (descendants, 200)
        let surface = try makeSurface()
        await surface.viewModel.loadThread()

        let view = try surface.inspect()
        for shown in ["Reply", "Quote", "Save"] {
            XCTAssertNoThrow(try view.find(button: shown), shown)
        }
        XCTAssertNoThrow(try view.find(text: "Comments"))
        XCTAssertNoThrow(try view.find(VoteControls.self))
        XCTAssertThrowsError(try view.find(NativeCommunityReviewNotice.self))
    }

    func testAnUnpublishedPostTakesTagsButNoVotesOnThem() async throws {
        CannedFeedURLProtocol.handlers[postPath] = (detail(state: "automod_held"), 200)
        CannedFeedURLProtocol.handlers["/api/v1/entity-relations/post/root-1/category/topic"] = (relations, 200)

        let viewModel = try NativeTagManagementViewModel(
            client: makeClient(),
            routeMatch: XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/discussion/root-1/tags/topic")).match,
            subjectKind: .post
        )
        await viewModel.load()

        XCTAssertTrue(viewModel.subjectIsUnpublished)
        let list = NativeTagRelationList(viewModel: viewModel, canCreateVote: true)
        XCTAssertNoThrow(try list.inspect().find(text: "Swift"))
        XCTAssertThrowsError(try list.inspect().find(ViewType.Menu.self))
    }

    private func makeClient() throws -> APIClient {
        try APIClient(
            config: AppConfig(
                baseURL: XCTUnwrap(URL(string: "http://localhost:2999")),
                turnstileSiteKey: "test-site-key"
            ),
            cookieStorage: HTTPCookieStorage(),
            protocolClasses: [CannedFeedURLProtocol.self]
        )
    }

    private func makeSurface(viewer: String = "user-1") throws -> NativeCommentThreadSurface {
        try NativeCommentThreadSurface(
            client: makeClient(),
            routeMatch: NativeRouteCatalog.matchingRoute(for: "/discussion/root-1")?.match,
            currentUserId: viewer,
            isSignedIn: true,
            showSignIn: {}
        )
    }

    private func makeViewModel() throws -> NativeCommentThreadViewModel {
        try NativeCommentThreadViewModel(client: makeClient(), rootPostId: "root-1", currentUserId: "user-1")
    }

    private func loadedUnpublishedViewModel() async throws -> NativeCommentThreadViewModel {
        CannedFeedURLProtocol.handlers[descendantsPath] = (Data("{}".utf8), 404)
        let viewModel = try makeViewModel()
        await viewModel.loadThread()
        return viewModel
    }

    private func serveDetail(state: String?) {
        CannedFeedURLProtocol.handlers[postPath] = (detail(state: state), 200)
    }

    /// The first read, the save, then the read that follows it.
    private func queueEdit(reread: (Data, Int, TimeInterval)) {
        CannedFeedURLProtocol.queuedHandlers[postPath] = [
            (detail(state: "pending_approval"), 200, 0),
            (patched, 200, 0),
            reread
        ]
    }

    private func isLoaded(_ state: LoadState) -> Bool {
        guard case .loaded = state else { return false }
        return true
    }

    /// Keys every post carries, as `null` while nothing has happened to it.
    private let unsetFields = [
        "deleted_at", "deleted_by_id", "locked_at", "locked_by_id", "archived_at", "archived_by_id",
        "clearance_reason", "clearance_updated_at", "updated_by_id"
    ].map { "\"\($0)\": null" }.joined(separator: ", ")

    private func post(markdown: String, removed: Bool = false) -> String {
        """
        {
          "id": "root-1", "slug": "root", "post_type": "discussion", "title": "Root",
          "markdown": "\(markdown)", "html": "<p>\(markdown)</p>", "created_by_id": "user-1",
          "created_at": "2026-01-01T00:00:00Z", "broadcast": "everyone", "privacy": "public",
          "is_anonymous": false, "community_id": "community-1",
          "can_edit_content": true, "can_delete": true,
          "removed_from_community": \(removed), "root_post_id": null, \(unsetFields)
        }
        """
    }

    private func detail(state: String?, markdown: String = "Body") -> Data {
        let field = state.map { ", \"community_review_state\": \"\($0)\"" } ?? ""
        return Data("{ \"post\": \(post(markdown: markdown))\(field) }".utf8)
    }

    private var patched: Data {
        Data("{ \"post\": \(post(markdown: "Edited")) }".utf8)
    }

    private var descendants: Data {
        Data("""
        {
          "results": [{ "entity_id": "comment-a" }],
          "page_info": { "has_next_page": false, "start_cursor": null, "end_cursor": null },
          "posts": {
            "comment-a": {
              "id": "comment-a", "post_type": "comment", "markdown": "Reply", "parent_post_id": "root-1",
              "root_post_id": "root-1", "created_by_id": "user-2", "created_at": "2026-01-01T00:01:00Z",
              "privacy": "public", "is_anonymous": false, "community_id": "community-1", \(unsetFields)
            }
          }
        }
        """.utf8)
    }

    private var relations: Data {
        Data("""
        {
          "results": [{ "id": "relation-1" }],
          "page_info": { "has_next_page": false, "end_cursor": null, "start_cursor": null },
          "entity_relations": {
            "relation-1": {
              "id": "relation-1", "subject_id": "root-1", "object_id": "topic-2",
              "created_at": "2026-01-01T00:00:00Z", "created_by_id": "user-1",
              "deleted_at": null, "deleted_by_id": null, "votes_count_up": 1, "votes_count_down": 0,
              "votes_score_net": 1, "votes_score_sort": 1,
              "object_data": { "id": "topic-2", "name": "Swift", "slug": "swift", "topic_type": "topic" }
            }
          }
        }
        """.utf8)
    }
}
