import SwiftUI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

struct CommunityApprovalQueueView: View {
    @Environment(\.locale)
    private var locale
    @State
    var viewModel: CommunityApprovalQueueViewModel
    var onReviewed: (UiMessage) -> Void = { _ in }
    var onNavigate: (String) -> Void = { _ in }

    var body: some View {
        if viewModel.canModerate {
            VStack(alignment: .leading, spacing: Spacing.sm) {
                Text(UiMessages.string(.nativeSwiftCommunitiesPendingPosts, locale: locale))
                    .font(Typography.headline)
                    .accessibilityAddTraits(.isHeader)
                ForEach(viewModel.pagination.items) { entry in
                    postCard(entry)
                }
                if viewModel.pagination.isLoading { ProgressView() }
                if viewModel.pagination.lastError != nil {
                    Text(UiMessages.string(.nativeSwiftEmptyStateUnableToLoad, locale: locale))
                    Button(UiMessages.string(.nativeCommonRetry, locale: locale)) {
                        Task { await viewModel.loadNextPage() }
                    }
                    .disabled(viewModel.pagination.isLoading)
                }
                HybridPaginationControl(
                    hasMore: viewModel.pagination.hasLoadedPage && viewModel.pagination.hasMore,
                    isLoading: viewModel.pagination.isLoading,
                    hasError: viewModel.pagination.lastError != nil,
                    accessibilityIdentifier: "community-approval-queue-pagination"
                ) {
                    await viewModel.loadNextPage()
                }
            }
            .task {
                if !viewModel.pagination.hasLoadedPage { await viewModel.loadNextPage() }
            }
        }
    }

    private func postCard(_ entry: CommunityModerationQueueEntry) -> some View {
        VStack(alignment: .leading, spacing: Spacing.xs) {
            if entry.targetPath != nil {
                Button {
                    if let path = entry.targetPath { onNavigate(path) }
                } label: {
                    Text(verbatim: UiMessages.string(.userContent(entry.targetLabel), locale: locale))
                }
                .disabled(!entry.targetAvailable)
                .accessibilityIdentifier("community-approval-post-\(entry.id)")
            }
            if let hold = entry.automodHold {
                Text(UiMessages.string(.extractedCommunitiesModQueuePostsHeldByAutomod6c1e5a90, locale: locale))
                    .font(Typography.subheadline)
                    .accessibilityIdentifier("community-automod-hold-\(entry.id)")
                if let ruleText = hold.ruleText, !ruleText.isEmpty {
                    Text(verbatim: UiMessages.string(
                        .message(
                            .extractedCommunitiesModQueuePostsAutomodRule2a7d4b18,
                            parameters: ["rule": ruleText]
                        ),
                        locale: locale
                    ))
                    .accessibilityIdentifier("community-automod-hold-rule-\(entry.id)")
                }
            }
            if let content = entry.targetContent {
                Text(verbatim: UiMessages.string(.userContent(content.text), locale: locale))
                    .authoredContentLanguage(
                        declared: content.declaredLanguage,
                        detected: content.linguaRsDetectedLanguage
                    )
            }
            if let postId = entry.reviewablePostId {
                CommunityApprovalQueueReviewControls(viewModel: viewModel, postId: postId, onReviewed: onReviewed)
            }
        }
        .padding(Spacing.sm)
    }
}
