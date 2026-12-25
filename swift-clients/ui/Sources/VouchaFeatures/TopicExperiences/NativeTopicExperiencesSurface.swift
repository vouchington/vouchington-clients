import SwiftUI
import VouchaAPI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

/// The Experiences section of a topic: summary, time range, timeline and list, in the web's order.
struct NativeTopicExperiencesSurface: View {
    @State
    var viewModel: NativeTopicExperiencesViewModel
    let topic: String
    let onNavigateToTargetPath: (String) -> Void

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.md) {
            if case let .error(error) = viewModel.summaryState {
                ErrorStateView(error: error) { await viewModel.reloadSummary() }
            } else {
                TopicExperienceSummaryView(counts: viewModel.summary)
            }
            PostTimeRangePicker(range: viewModel.timeRange, defaultRange: .allTime) { range in
                Task { await viewModel.select(timeRange: range) }
            }
            list
        }
        .task(id: topic) { await viewModel.show(topic: topic) }
    }

    @ViewBuilder
    private var list: some View {
        let pagination = viewModel.pagination
        if pagination.items.isEmpty, let error = pagination.lastError {
            ErrorStateView(error: error) { await viewModel.loadMore() }
        } else if pagination.items.isEmpty, pagination.hasLoadedPage, !pagination.hasMore {
            EmptyStateView(
                icon: "tray",
                title: .message(.sharedTopicExperiencesEmpty),
                message: .message(.extractedPostsPostListTryAdjustingYourSearchOrFilters54f7b4c2)
            )
        } else {
            if pagination.items.isEmpty {
                if pagination.isLoading { ProgressView().frame(maxWidth: .infinity) }
            } else {
                TopicExperienceTimelineView(timeline: .init(rows: pagination.items), open: open)
                LazyVStack(alignment: .leading, spacing: Spacing.sm) {
                    ForEach(pagination.items) { TopicExperienceRowView(row: $0, open: open) }
                }
            }
            HybridPaginationControl(
                hasMore: pagination.hasLoadedPage && pagination.hasMore,
                isLoading: pagination.isLoading,
                hasError: pagination.lastError != nil,
                automaticLoadingPaused: pagination.needsManualContinuation
            ) {
                await viewModel.loadMore()
            }
        }
    }

    private func open(_ row: TopicExperienceRow) {
        guard let path = NativeBookmarkRow.postPath(type: .experience, id: row.id, slug: row.slug) else { return }
        onNavigateToTargetPath(path)
    }
}
