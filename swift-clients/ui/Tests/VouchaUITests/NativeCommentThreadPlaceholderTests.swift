import Foundation
import ViewInspector
import VouchaAPI
import VouchaDesignSystem
@testable import VouchaFeatures
import VouchaLocalization
import VouchaModels
import VouchaTestSupport
import XCTest

@MainActor
final class NativeCommentThreadPlaceholderTests: XCTestCase {
    func testPendingAncestorAndInReviewReplyShowReviewLabelButDiscussionDoesNot() throws {
        let envelope = try JSONDecoder.vouchaFixtureDecoder.decode(
            PostThreadEnvelope.self,
            from: ApiFixtureLoader.data("native.comments.ancestors.bounded.deep-initial")
        )
        let ancestor = try XCTUnwrap(envelope.posts["bounded-ancestor-comment-6"])
        let reply = try XCTUnwrap(envelope.posts["bounded-ancestor-comment-7"])
        let surface = NativeCommentThreadSurface(
            client: nil, routeMatch: nil, currentUserId: reply.createdById,
            isSignedIn: true, showSignIn: {}
        )
        surface.viewModel.rootPost = try XCTUnwrap(envelope.posts["bounded-ancestor-root"])
        surface.viewModel.ancestorPosts = [ancestor]
        surface.viewModel.commentTree = [NativeCommentThreadNode(post: reply)]
        let sections = try surface.inspect().findAll(ViewType.View<CommentThreadPostSection>.self)
        let labeled = try sections.compactMap { section -> String? in
            guard (try? section.find(text: "Pending review")) != nil else { return nil }
            return try section.actualView().post.id
        }
        XCTAssertEqual(labeled, [ancestor.id, reply.id])
    }

    func testOtherStatusesDeletedAndPlaceholderCommentsHaveNoPendingReviewLabel() throws {
        var deleted = try placeholder(nil, status: .pending)
        deleted.deletedAt = Date(timeIntervalSince1970: 1)
        for post in try [
            placeholder(nil, status: nil), placeholder(nil, status: .approved),
            placeholder(nil, status: .rejected), deleted,
            placeholder("deleted", status: .pending), placeholder("unmoderated", status: .inReview)
        ] {
            let rendered = try section(post).inspect()
            XCTAssertThrowsError(try rendered.find(text: "Pending review"))
        }
    }

    func testBothPlaceholderStatesHideAuthorContentMediaAndAllActions() throws {
        for (state, label) in [("deleted", "Deleted"), ("unmoderated", "Pending")] {
            let post = try placeholder(state)
            let section = section(post)
            XCTAssertNoThrow(try section.inspect().find(text: label))
            for content in ["Secret author", "Secret body", "Secret title", "/discussion/root/comment/a"] {
                XCTAssertThrowsError(try section.inspect().find(text: content))
            }
            for action in ["Reply", "Quote", "Save", "Report", "Edit", "Delete", "Lock"] {
                XCTAssertThrowsError(try section.inspect().find(button: action))
            }
            XCTAssertThrowsError(try section.inspect().find(PostAuthorAvatar.self))
            XCTAssertThrowsError(try section.inspect().find(ProviderEmbedPreview.self))
            XCTAssertFalse(post.canShowAuthoredMedia(isStaffViewer: true))
            XCTAssertEqual(post.withRenderedHtml("<p>Secret body</p>").placeholderState, state)
        }
    }

    func testCollapsedHeadersUseDirectChildMetricsForRegularAndPlaceholderComments() throws {
        for state in [nil, "deleted", "unmoderated"] as [String?] {
            let post = try placeholder(state)
            let model = NativeCommentThreadNode(post: post)
            let detail = try JSONDecoder.vouchaFixtureDecoder.decode(
                PostEnvelope.self, from: ApiFixtureLoader.data("native.comments.post-detail.capped-metrics")
            )
            let metrics = try XCTUnwrap(detail.postMetrics)
            XCTAssertTrue(metrics.bookmarksCapped.follow)
            XCTAssertTrue(metrics.bookmarksCapped.save)
            XCTAssertTrue(metrics.countCapped.descendants)
            XCTAssertTrue(metrics.countCapped.children)
            try assertCollapsedCount(post, model, metrics, expected: "1K+ replies")
            let exact = try JSONDecoder.vouchaFixtureDecoder.decode(
                PostEnvelope.self, from: ApiFixtureLoader.data("native.comments.post-detail.default")
            )
            try assertCollapsedCount(post, model, XCTUnwrap(exact.postMetrics), expected: "2")
        }
    }

    private func assertCollapsedCount(
        _ post: Post, _ model: NativeCommentThreadNode, _ metrics: PostMetrics, expected: String
    ) throws {
        let view = NativeCommentThreadNodeView(
            node: model, rootPostId: "root", rootPostType: "discussion", depth: 0,
            collapsedIds: [post.id], isSignedIn: true, canCreateVote: true,
            showSignIn: {}, currentUserId: "staff", hideDownCount: false,
            inFlightVotePostIds: [], bookmarksByPostId: [:], postEmbedsByPostId: [:],
            voteChoiceByPostId: [:], postMetricsById: [post.id: metrics],
            onToggleCollapse: { _ in }, onVote: { _, _ in }, onReply: { _ in },
            onQuote: { _ in }, onSave: { _ in }, onReport: { _ in }, onEdit: { _ in },
            onDelete: { _ in }, onLock: { _ in }
        )
        XCTAssertNoThrow(try view.inspect().find(text: expected))
        XCTAssertThrowsError(try view.inspect().find(text: "1,000"))
        XCTAssertThrowsError(try view.inspect().find(text: "Secret body"))
    }

    func testPlaceholderDescendantKeepsItsVisibleRepliesInTree() throws {
        let deleted = try placeholder("deleted", parent: CommentFixture.root, id: "deleted-comment")
        let child = try placeholder(nil, parent: deleted.id)
        let tree = NativeCommentThreadViewModel.buildTree(posts: [child, deleted])
        XCTAssertEqual(tree.map(\.id), [deleted.id])
        XCTAssertEqual(tree.first?.children.map(\.id), [child.id])
        XCTAssertEqual(tree.first?.post.placeholderState, "deleted")
    }

    func testExpandedSubtreeFailureShowsNativeRetryAction() async throws {
        let post = try placeholder("unmoderated")
        var pagination = CursorPaginationState<Post>()
        let request = try XCTUnwrap(pagination.beginNextPage())
        pagination.fail(request, error: .api(statusCode: 503, preconditionCode: nil))
        let retry = expectation(description: "Retry requested for hidden subtree")
        let view = NativeCommentThreadNodeView(
            node: NativeCommentThreadNode(post: post), rootPostId: "root", rootPostType: "discussion", depth: 0,
            collapsedIds: [], isSignedIn: true, canCreateVote: true,
            showSignIn: {}, currentUserId: "staff", hideDownCount: false,
            inFlightVotePostIds: [], bookmarksByPostId: [:], postEmbedsByPostId: [:],
            voteChoiceByPostId: [:], subtreePagination: [post.id: pagination],
            onLoadHiddenDescendants: { id in
                XCTAssertEqual(id, post.id)
                retry.fulfill()
            },
            onToggleCollapse: { _ in }, onVote: { _, _ in }, onReply: { _ in },
            onQuote: { _ in }, onSave: { _ in }, onReport: { _ in }, onEdit: { _ in },
            onDelete: { _ in }, onLock: { _ in }
        )
        try view.inspect().find(button: "Try Again").tap()
        await fulfillment(of: [retry], timeout: 2)
    }

    private func placeholder(
        _ state: String?, parent: String = "root", id: String = "unsafe-comment", status: ClearanceStatus? = .approved
    ) throws -> Post {
        let envelope = try JSONDecoder.vouchaFixtureDecoder.decode(
            PostThreadEnvelope.self,
            from: ApiFixtureLoader.data("native.comments.descendants.default")
        )
        let author = try XCTUnwrap(envelope.posts[CommentFixture.a]?.createdBy)
        return Post(
            id: id, slug: nil, postType: .comment, title: "Secret title",
            markdown: "Secret body", html: nil, parentId: parent, rootId: "root",
            createdById: author.id, createdAt: Date(timeIntervalSince1970: 0),
            broadcast: .everyone, privacy: .public, isAnonymous: false, communityId: nil,
            clearanceStatus: status, createdBy: author, canEditContent: true,
            canDelete: true, canLock: true, placeholderState: state
        )
    }

    private func section(_ post: Post) -> CommentThreadPostSection {
        CommentThreadPostSection(
            title: .verbatim("Secret author"), post: post, embed: nil,
            pathText: "/discussion/root/comment/a", voteChoice: nil,
            isSignedIn: true, canCreateVote: true, showSignIn: {}, hideDownCount: false,
            isRoot: false, isCollapsed: false, onToggleCollapse: {}, onVote: { _ in },
            onReply: {}, onQuote: {}, onSave: {}, onReport: {}, onEdit: {}, onDelete: {},
            onLock: {}, isSaved: false, currentUserId: "staff", isStaffViewer: true
        )
    }
}
