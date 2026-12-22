import SwiftUI
import VouchaCore
import VouchaDesignSystem
import VouchaLocalization

extension NativeDetailSurface {
    /// Private to the viewer, so signed-out visitors get neither the section nor a request.
    @ViewBuilder var topicFollowContext: some View {
        if entry.destinationIdentifier == .topicDetail, isSignedIn, showsRows,
           viewModel.routeMatch?.path.hasPrefix("/instance/") != true,
           let client = viewModel.client, let topicId = viewModel.topicDetailId {
            NativeTopicFollowContextSection(
                topicId: topicId,
                viewerId: currentUserId,
                imageConfig: AppConfig(baseURL: client.baseURL, imageBaseURL: client.imageBaseURL),
                onNavigate: onNavigate,
                viewModel: NativeTopicFollowContextViewModel(client: client)
            )
            .id("\(topicId)|\(currentUserId ?? "")")
        }
    }

    @ViewBuilder
    var destinationRows: some View {
        if showsRows {
            NativeRowsSurface(
                rows: viewModel.rows,
                state: viewModel.state,
                retry: nativeRetryAction(for: viewModel),
                onNavigate: onNavigate,
                isStaffViewer: viewModel.isStaffViewer,
                showStaffClient: true
            )
            if viewModel.rows.isEmpty, !viewModel.isLoading {
                EmptyStateView(
                    icon: entry.destinationIdentifier?.rawValueIcon ?? "square.dashed",
                    title: entry.presentationFamilyText
                        ?? .message(.nativeSwiftRouteSurfaceMatchedRoute),
                    message: .verbatim(entry.representativePath)
                )
            }
            HybridPaginationControl(
                hasMore: viewModel.crawlHistoryPagination.hasLoadedPage && viewModel.crawlHistoryPagination.hasMore,
                isLoading: viewModel.crawlHistoryPagination.isLoading,
                hasError: viewModel.crawlHistoryPagination.lastError != nil,
                accessibilityIdentifier: "crawl-history-pagination-control"
            ) {
                await viewModel.loadMoreCrawlHistory()
            }
        }
    }
}
