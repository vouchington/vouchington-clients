import SwiftUI
import VouchaDesignSystem
import VouchaLocalization

extension ListsView {
    var listPicker: some View {
        LazyVStack(alignment: .leading, spacing: Spacing.sm) {
            ForEach(viewModel.lists) { list in
                Button {
                    Task { await viewModel.selectList(list) }
                } label: {
                    ListsSummaryRow(
                        list: list, isSelected: viewModel.selectedList?.id == list.id,
                        isStaffViewer: isStaffViewer
                    )
                }
                .buttonStyle(.plain)
            }
            HybridPaginationControl(
                hasMore: viewModel.listPagination.hasLoadedPage && viewModel.listPagination.hasMore,
                isLoading: viewModel.listPagination.isLoading,
                hasError: viewModel.listPagination.lastError != nil
            ) {
                await viewModel.loadMoreLists()
            }
        }
    }
}

extension EnvironmentValues {
    @Entry var hideListDownCount = true
    @Entry var listStaffViewer = false
    @Entry var listViewerId: String?
}

struct SelectedListItems: View {
    @Environment(\.listStaffViewer)
    private var listStaffViewer
    @Environment(\.listViewerId)
    private var listViewerId
    @Environment(\.hideListDownCount)
    private var hideDownCount
    @Environment(\.locale)
    private var nativeUiLocale
    @State private var mode = ReadingCardMode.compact
    let viewModel: ListsViewModel
    let isStaffViewer: Bool

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.sm) {
            if let selectedList = viewModel.selectedList,
               selectedList.provenance != nil || (isStaffViewer && selectedList.staffProvenance != nil) {
                ProvenanceBadge(
                    provenance: selectedList.provenance,
                    staffProvenance: selectedList.staffProvenance,
                    isStaffViewer: isStaffViewer,
                    showClient: true
                )
            }
            switch viewModel.itemState {
            case .loading:
                LoadingView(label: UiMessages.string(.nativeSwiftListsLoadingItems, locale: nativeUiLocale))
            case let .error(error):
                ErrorStateView(error: error) {
                    await viewModel.loadItems()
                }
            default:
                if viewModel.items.isEmpty, !viewModel.itemPagination.hasMore {
                    EmptyStateView(
                        icon: "tray",
                        title: .message(.nativeSwiftEmptyStateNoListItems),
                        message: .message(.nativeSwiftEmptyStateNoListItemsMessage)
                    )
                } else {
                    LazyVStack(alignment: .leading, spacing: Spacing.sm) {
                        if viewModel.items.contains(where: { $0.card != nil }) {
                            ReadingCardPicker(mode: $mode)
                        }
                        ForEach(viewModel.items) { item in
                            if let card = item.card {
                                ReadingCardView(
                                    card: card, mode: mode, client: viewModel.client,
                                    viewerId: listViewerId ?? viewModel.followed?.session.viewerId,
                                    hideDownCount: hideDownCount, isStaffViewer: isStaffViewer || listStaffViewer,
                                    fallbackTitle: item.entityLabel
                                )
                            } else {
                                ListsItemRow(item: item)
                            }
                        }
                        HybridPaginationControl(
                            hasMore: viewModel.itemPagination.hasLoadedPage && viewModel.itemPagination.hasMore,
                            isLoading: viewModel.itemPagination.isLoading,
                            hasError: viewModel.itemPagination.lastError != nil,
                            automaticLoadingPaused: viewModel.itemPagination.needsManualContinuation
                        ) {
                            await viewModel.loadMoreItems()
                        }
                    }
                }
            }
        }
    }
}
