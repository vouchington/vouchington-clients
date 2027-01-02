import SwiftUI
import VouchaDesignSystem
import VouchaLocalization

struct CommunityBrowseSurface: View {
    @Environment(\.locale)
    var nativeUiLocale
    @State
    var viewModel: CommunityBrowseViewModel
    var isStaffViewer = false
    var isSignedIn = true
    var onNavigate: (String) -> Void = { _ in }

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.md) {
            HStack(spacing: Spacing.sm) {
                TextField(
                    UiMessages.string(.nativeSwiftCommunitiesSearchCommunities, locale: nativeUiLocale),
                    text: $viewModel.query
                )
                .textFieldStyle(.roundedBorder)
                Button(UiMessages.string(.nativeSwiftCommonSearch, locale: nativeUiLocale)) {
                    Task { await viewModel.search(query: viewModel.query) }
                }
                .buttonStyle(.borderedProminent)
            }

            Picker(
                UiMessages.string(.nativeSwiftModerationReportsSort, locale: nativeUiLocale),
                selection: Binding(
                    get: { viewModel.sort },
                    set: { sort in Task { await viewModel.changeSort(to: sort) } }
                )
            ) {
                ForEach(CommunityBrowseSort.allCases, id: \.self) { sort in
                    Text(UiMessages.string(sort.title, locale: nativeUiLocale)).tag(sort)
                }
            }

            ScrollView {
                LazyVStack(alignment: .leading, spacing: Spacing.sm) {
                    ForEach(Array(viewModel.rows.enumerated()), id: \.element.id) { position, row in
                        HStack(alignment: .top, spacing: Spacing.sm) {
                            CommunityPlacementAvatar(
                                placement: row.profileImagePlacement,
                                imageConfig: viewModel.imageConfig
                            )
                            NativeSurfaceRow(row: .init(
                                icon: "person.3",
                                title: .verbatim(row.title),
                                detail: .joined([.verbatim(row.detail), row.metrics]),
                                provenance: row.provenance,
                                staffProvenance: row.staffProvenance
                            ), isStaffViewer: isStaffViewer, showsLeadingIcon: false)
                            if isSignedIn, row.hasActiveBan {
                                PersonalCommunityBanButton(onNavigate: onNavigate)
                            }
                        }
                        .readerItem(row.id, position: position)
                    }

                    HybridPaginationControl(
                        hasMore: viewModel.pagination.hasLoadedPage && viewModel.pagination.hasMore,
                        isLoading: viewModel.pagination.isLoading,
                        hasError: viewModel.pagination.lastError != nil
                    ) {
                        await viewModel.loadNextPage()
                    }
                }
            }
        }
        .trackingImpressions(.communities, query: [viewModel.sort.rawValue, viewModel.submittedQuery])
        .readerActivity(client: isSignedIn ? viewModel.client : nil)
        .task(id: isStaffViewer) { await viewModel.load() }
    }
}
