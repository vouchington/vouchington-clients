import SwiftUI
import VouchaDesignSystem

extension CommunityWorkspaceSurface {
    @ViewBuilder var pendingReports: some View {
        ForEach(viewModel.pendingReportPagination.items) { report in
            CommunityPendingReportCard(
                report: report,
                isStaff: isSignedIn && (viewModel.isAdministrator || viewModel.isSiteModerator),
                onNavigate: onNavigate
            )
        }
        HybridPaginationControl(
            hasMore: viewModel.pendingReportPagination.hasLoadedPage
                && viewModel.pendingReportPagination.hasMore,
            isLoading: viewModel.pendingReportPagination.isLoading,
            hasError: viewModel.pendingReportPagination.lastError != nil,
            accessibilityIdentifier: "community-pending-reports-pagination"
        ) {
            await viewModel.loadMorePendingReports()
        }
    }
}
