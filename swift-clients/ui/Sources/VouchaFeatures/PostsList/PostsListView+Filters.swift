import SwiftUI
import VouchaAPI
import VouchaDesignSystem
import VouchaLocalization

extension PostsListView {
    var postFilters: some View {
        VStack {
            filterPicker
            if !viewModel.isFeed, !timeRangeOptions.isEmpty {
                PostTimeRangePicker(
                    range: viewModel.selectedTimeRange,
                    options: timeRangeOptions.filter { viewModel.timeRangeOptions.contains($0) }
                ) { range in
                    guard range != viewModel.selectedTimeRange else { return }
                    filterQueue?.enqueue(ProductEvent(feed: .posts, filter: .timeRange, value: range.rawValue))
                    Task { await viewModel.selectTimeRange(range) }
                }
            }
        }
    }

    private var filterPicker: some View {
        Picker(
            UiMessages.string(.nativeSwiftListsFilter, locale: nativeUiLocale),
            selection: $viewModel.filter.recordingFilter(
                .tab, feed: .posts, queue: filterQueue
            ) { $0.rawValue }
        ) {
            ForEach(PostFilter.allCases) { filter in
                Text(UiMessages.string(filter.titleKey, locale: nativeUiLocale)).tag(filter)
            }
        }
        .pickerStyle(.segmented)
        .padding(.horizontal, Spacing.md)
    }
}
