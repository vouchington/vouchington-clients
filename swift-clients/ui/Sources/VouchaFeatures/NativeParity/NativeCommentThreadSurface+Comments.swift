import SwiftUI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

extension NativeCommentThreadSurface {
    func commentsSection(rootPost: Post) -> some View {
        VStack(alignment: .leading, spacing: Spacing.md) {
            Text(UiMessages.string(.nativeSwiftCommentThreadComments, locale: nativeUiLocale))
                .font(Typography.headline)
            if viewModel.commentTree.isEmpty {
                EmptyStateView(
                    icon: "bubble.left",
                    title: .message(.nativeSwiftEmptyStateNoComments),
                    message: .message(.nativeSwiftEmptyStateNoCommentsMessage)
                )
            } else {
                ForEach(viewModel.commentTree) { node in
                    NativeCommentThreadNodeView(
                        node: node,
                        imageConfig: imageConfig,
                        rootPostId: viewModel.rootPostId,
                        rootPostType: threadRootType(rootPost),
                        depth: 0,
                        collapsedIds: viewModel.collapsedCommentIds,
                        isSignedIn: isSignedIn,
                        canCreateVote: canCreateVote,
                        showSignIn: showSignIn,
                        currentUserId: currentUserId,
                        isStaffViewer: isStaffViewer,
                        onNavigate: onNavigate,
                        hideDownCount: hideDownCount,
                        inFlightVotePostIds: viewModel.inFlightVotePostIds,
                        bookmarksByPostId: viewModel.bookmarksByPostId,
                        postEmbedsByPostId: viewModel.postEmbedsByPostId,
                        voteChoiceByPostId: viewModel.voteChoicesByPostId,
                        postMetricsById: viewModel.postMetricsById,
                        inFlightCollapseIds: viewModel.inFlightCollapseIds,
                        subtreePagination: viewModel.subtreePagination,
                        onLoadHiddenDescendants: viewModel.loadMoreHiddenDescendants(commentId:),
                        onToggleCollapse: { id in Task { await viewModel.toggleCollapse(commentId: id) } },
                        onVote: { handleVote(postId: $0, choice: $1) },
                        onReply: { startReply(postId: $0, quote: false) },
                        onQuote: { startQuote(post: $0) },
                        onSave: { handleSave(postId: $0) },
                        onReport: { startReport(post: $0) },
                        onEdit: { startEdit(post: $0) },
                        onDelete: { startDelete(post: $0) },
                        onLock: { handleLock(post: $0) },
                        reveals: viewModel.commentReveals
                    )
                }
            }
            descendantPaginationControl
        }
    }
}
