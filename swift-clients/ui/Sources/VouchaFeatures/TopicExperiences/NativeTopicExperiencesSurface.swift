import SwiftUI
import VouchaAPI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

/// The Experiences section of a topic: summary, time range, timeline and list, in the web's order.
struct NativeTopicExperiencesSurface: View {
    @Environment(\.locale)
    private var locale
    @State
    var viewModel: NativeTopicExperiencesViewModel
    let topic: String
    let onNavigateToTargetPath: (String) -> Void
    var filterQueue: ProductEventQueue?

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.md) {
            if case let .error(error) = viewModel.summaryState {
                ErrorStateView(error: error) { await viewModel.reloadSummary() }
            } else {
                TopicExperienceSummaryView(counts: viewModel.summary)
            }
            filters
            PostTimeRangePicker(range: viewModel.timeRange, defaultRange: .allTime) { range in
                Task { await viewModel.select(timeRange: range, queue: filterQueue) }
            }
            list
        }
        .trackingImpressions(viewModel.topicId.map(ProductEvent.ReadingList.topicPosts), query: [
            viewModel.timeRange.rawValue, String(viewModel.hot), viewModel.search
        ])
        .task(id: topic) { await viewModel.show(topic: topic) }
    }

    @ViewBuilder
    private var filters: some View {
        TextField(
            UiMessages.string(.extractedPostsPostFiltersSearchByTextOrTopicA76eda0f, locale: locale),
            text: $viewModel.searchText
        )
        .textFieldStyle(.roundedBorder)
        .submitLabel(.search)
        .onSubmit { Task { await viewModel.applyFilters(hot: viewModel.hot) } }
        Picker(
            UiMessages.string(.extractedSharedListFiltersSortList8d6c012f, locale: locale),
            selection: Binding(get: { viewModel.hot }, set: { hot in
                Task { await viewModel.applyFilters(hot: hot, queue: filterQueue) }
            })
        ) {
            Text(UiMessages.string(.extractedPostsPostFiltersNew18fdd549, locale: locale)).tag(false)
            Text(UiMessages.string(.extractedPostsPostFiltersHot0ec53894, locale: locale)).tag(true)
        }
        .pickerStyle(.segmented)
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
                    ForEach(Array(pagination.items.enumerated()), id: \.element.id) { position, row in
                        TopicExperienceRowView(row: row, open: open)
                            .readerItem(row.id, position: position)
                    }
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
