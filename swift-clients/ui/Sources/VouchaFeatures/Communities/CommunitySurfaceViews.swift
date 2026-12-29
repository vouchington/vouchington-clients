import SwiftUI
import VouchaAPI
import VouchaCore
import VouchaDesignSystem
import VouchaLocalization

struct CommunityWorkspaceSurface: View {
    @Environment(\.locale)
    var nativeUiLocale
    @State
    var viewModel: CommunityDetailViewModel
    var isSignedIn = true
    var showSignIn: () -> Void = {}
    var onNavigate: (String) -> Void = { _ in }
    @AccessibilityFocusState
    private var focusedModlogRow: String?

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: Spacing.md) {
                CommunityPlacementImages(
                    community: viewModel.communityDetail?.community,
                    imageConfig: viewModel.imageConfig
                )
                Text(verbatim: UiMessages.string(viewModel.summary.title, locale: nativeUiLocale))
                    .font(Typography.largeTitle)
                ProvenanceBadge(
                    provenance: viewModel.communityDetail?.community.provenance,
                    staffProvenance: viewModel.communityDetail?.community.staffProvenance,
                    isStaffViewer: viewModel.isAdministrator || viewModel.isSiteModerator,
                    showClient: true
                )
                Text(verbatim: UiMessages.string(viewModel.summary.detail, locale: nativeUiLocale))
                    .foregroundStyle(.secondary)
                Text(verbatim: UiMessages.string(viewModel.summary.activity, locale: nativeUiLocale))
                    .font(Typography.caption)

                if viewModel.visibleTabs.count > 1 {
                    Picker(
                        UiMessages.string(.nativeSwiftCommunitiesCommunityTabs, locale: nativeUiLocale),
                        selection: $viewModel.selectedTab
                    ) {
                        ForEach(viewModel.visibleTabs) { tab in
                            Text(UiMessages.string(tab.titleKey, locale: nativeUiLocale)).tag(tab)
                        }
                    }
                    .pickerStyle(.segmented)
                    .onChange(of: viewModel.selectedTab) { _, _ in
                        Task { await viewModel.load() }
                    }
                }

                membershipAndTabs
                CommunityDetailActionPanel(
                    viewModel: viewModel, isSignedIn: isSignedIn,
                    showSignIn: showSignIn, onNavigate: onNavigate
                )
                if viewModel.selectedTab == .moderationAnalytics {
                    ModerationTransparencyRangePicker(
                        range: viewModel.moderationTransparencyRange,
                        todayLabelKey: viewModel.canViewRawModerationAnalytics
                            ? .nativeSwiftGrowthDashboardToday
                            : .nativeSwiftCommunityRowsTransparencyLatestReleasedDay
                    ) { range in
                        Task { await viewModel.selectModerationTransparencyRange(range) }
                    }
                }

                if viewModel.selectedTab == .restrictions {
                    CommunityRestrictionStatusPicker(viewModel: viewModel)
                }

                if viewModel.selectedTab == .modmail, let header = viewModel.modmailThreadHeader {
                    CommunityModmailHeaderView(header: header, onNavigate: onNavigate)
                }

                LazyVStack(alignment: .leading, spacing: Spacing.sm) {
                    ForEach(viewModel.summary.rows) { row in
                        rowView(row)
                        if !row.seriesMembers.isEmpty {
                            ExperienceSeriesLinks(
                                label: .sharedExperienceSeriesLatest, members: row.seriesMembers,
                                currentPostId: row.id, onNavigate: onNavigate
                            )
                        }
                        if let labelState = viewModel.awaitedLabelState(sourceKey: row.id) {
                            CommunityAutomodLabelControls(viewModel: viewModel, sourceKey: row.id, state: labelState)
                        }
                        if let embed = viewModel.postEmbedsByPostId[row.id]
                            ?? viewModel.rssFeedItemEmbedsById[row.id] {
                            ProviderEmbedPreview(embed: embed)
                                .readerLink(viewModel.postEmbedsByPostId[row.id] == nil
                                    ? .article(row.id) : .post(row.id, embed))
                        }
                    }
                }

                CommunityTransparencyPaginationControl(viewModel: viewModel)

                if viewModel.selectedTab != .modmail {
                    HybridPaginationControl(
                        hasMore: viewModel.rowPagination.hasLoadedPage && viewModel.rowPagination.hasMore,
                        isLoading: viewModel.rowPagination.isLoading,
                        hasError: viewModel.rowPagination.lastError != nil,
                        automaticLoadingPaused: viewModel.rowPagination.needsManualContinuation
                    ) {
                        await viewModel.loadMoreRows()
                    }
                }

                HybridPaginationControl(
                    hasMore: viewModel.automodPagination.hasLoadedPage
                        && viewModel.automodPagination.hasMore,
                    isLoading: viewModel.automodPagination.isLoading,
                    hasError: viewModel.automodPagination.lastError != nil
                ) {
                    await viewModel.loadMoreCommunityAutomodActions()
                }

                if viewModel.selectedTab == .moderation {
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

                if viewModel.modmailThreadId == nil {
                    HybridPaginationControl(
                        hasMore: viewModel.modmailThreadPagination.hasLoadedPage
                            && viewModel.modmailThreadPagination.hasMore,
                        isLoading: viewModel.modmailThreadPagination.isLoading,
                        hasError: viewModel.modmailThreadPagination.lastError != nil
                    ) {
                        await viewModel.loadMoreModmail()
                    }
                } else if viewModel.canLoadMoreModmail {
                    Button(
                        UiMessages.string(
                            viewModel.modmailPaginationError == nil
                                ? .nativeSwiftCommonLoadMore
                                : .nativeCommonRetry,
                            locale: nativeUiLocale
                        ),
                        systemImage: "arrow.down.circle"
                    ) {
                        Task { await viewModel.loadMoreModmail() }
                    }
                    .disabled(viewModel.isLoadingMoreModmail)
                }

                if let paginationError = viewModel.modmailPaginationError {
                    Text(UiMessages.string(paginationError, locale: nativeUiLocale))
                        .font(Typography.caption)
                        .foregroundStyle(.red)
                }

                stateText(viewModel.state, locale: nativeUiLocale)
                if let status = viewModel.statusMessage {
                    Text(UiMessages.string(status, locale: nativeUiLocale)).font(Typography.caption)
                    if status == UiMessage(.moderationModlogReturnedToQueue) {
                        CommunityReturnedToQueueActions(openQueue: viewModel.openReturnedPostQueue)
                    }
                }
            }
        }
        .scrollPosition(id: $viewModel.approvalQueue.scrollPosition, anchor: .top)
        .readerActivity(client: isSignedIn ? viewModel.client : nil)
        .task { await viewModel.load() }
        .onDisappear { viewModel.dismissInviteCode() }
    }
}

private extension CommunityWorkspaceSurface {
    @ViewBuilder
    var membershipAndTabs: some View {
        CommunityActionRow(
            viewModel: viewModel, isSignedIn: isSignedIn, showSignIn: showSignIn, onNavigate: onNavigate
        )
        CommunityTabControls(viewModel: viewModel, isSignedIn: isSignedIn, showSignIn: showSignIn)
    }

    @ViewBuilder
    func rowView(_ row: NativeRouteDestinationRow) -> some View {
        if viewModel.selectedTab == .applications, let application = viewModel.applicationSummaries[row.id] {
            CommunityApplicationSummaryCard(viewModel: viewModel, application: application)
        } else if let entry = viewModel.modmailInboxEntry(rowId: row.id) {
            CommunityModmailThreadCard(entry: entry, onNavigate: onNavigate)
        } else if viewModel.selectedTab == .invites {
            CommunityInviteRowView(row: row, onNavigate: onNavigate)
        } else if viewModel.selectedTab == .modlog, let details = viewModel.modlogDetails(rowId: row.id) {
            CommunityModlogRowView(
                viewModel: viewModel, row: row, details: details, onNavigate: onNavigate,
                keepFocus: { focusedModlogRow = row.id }
            )
            .accessibilityElement(children: .contain)
            .accessibilityFocused($focusedModlogRow, equals: row.id)
        } else {
            NativeSurfaceRow(row: row, isStaffViewer: viewModel.isAdministrator || viewModel.isSiteModerator)
        }
    }
}
