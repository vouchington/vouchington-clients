import SwiftUI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

struct NativeSearchSurface: View {
    @Environment(\.locale)
    var nativeUiLocale
    @Bindable
    var viewModel: NativeRouteSurfaceViewModel
    let initialQuery: String?
    let onNavigateToTargetPath: (String) -> Void
    @State
    private var appliedInitialQuery = false
    @State
    private var searchTask: Task<Void, Never>?

    init(
        viewModel: NativeRouteSurfaceViewModel,
        initialQuery: String? = nil,
        onNavigateToTargetPath: @escaping (String) -> Void = { _ in }
    ) {
        self.viewModel = viewModel
        self.initialQuery = initialQuery
        self.onNavigateToTargetPath = onNavigateToTargetPath
    }

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.md) {
            if viewModel.destination == .fediverseSearch {
                providerFilters
            } else {
                groupFilters
            }
            HStack(spacing: Spacing.sm) {
                TextField(
                    UiMessages.string(.nativeSwiftCommonSearch, locale: nativeUiLocale),
                    text: $viewModel.searchDraft
                )
                .textFieldStyle(.roundedBorder)
                Button(UiMessages.string(.nativeSwiftCommonSearch, locale: nativeUiLocale)) { performSearch() }
                    .buttonStyle(.borderedProminent)
                    .disabled(viewModel.searchDraft.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty || viewModel
                        .isLoading)
            }
            results
        }
        .task {
            guard !appliedInitialQuery, let initialQuery, !initialQuery.isEmpty else { return }
            appliedInitialQuery = true
            viewModel.searchDraft = initialQuery
            await viewModel.search(query: initialQuery)
        }
        .onDisappear { searchTask?.cancel() }
        .sheet(item: $viewModel.openedSearchList) { list in
            if let client = viewModel.client {
                PublicSearchListView(client: client, list: list, viewerId: viewModel.listViewerId)
            }
        }
    }

    private var groupFilters: some View {
        ScrollView(.horizontal, showsIndicators: false) {
            HStack(spacing: Spacing.sm) {
                groupButton(nil)
                Button(UiMessages.string(.extractedWebSearchPageWebSearchD04fc7d7, locale: nativeUiLocale)) {
                    viewModel.searchGroup = nil
                    viewModel.webResults.selected = true
                    performSearch()
                }
                .buttonStyle(.bordered)
                .tint(viewModel.webResults.selected ? Color.accentColor : Color.secondary)
                .accessibilityAddTraits(viewModel.webResults.selected ? .isSelected : [])
                ForEach(viewModel.searchGroups, id: \.self) { group in
                    groupButton(group)
                }
            }
        }
    }

    private func groupButton(_ group: OmnisearchGroup?) -> some View {
        Button(UiMessages.string(group?.title ?? .nativeSwiftCommonAll, locale: nativeUiLocale)) {
            guard group != viewModel.searchGroup || viewModel.webResults.selected else { return }
            viewModel.webResults.selected = false
            viewModel.searchGroup = group
            viewModel.productQueue.enqueue(.init(feed: .command, filter: .tab, value: group?.rawValue ?? "all"))
            performSearch()
        }
        .buttonStyle(.bordered)
        .tint(!viewModel.webResults.selected && group == viewModel.searchGroup ? Color.accentColor : Color.secondary)
        .accessibilityAddTraits(!viewModel.webResults.selected && group == viewModel.searchGroup ? .isSelected : [])
    }

    private var providerFilters: some View {
        ScrollView(.horizontal, showsIndicators: false) {
            HStack(spacing: Spacing.sm) {
                ForEach(FediverseProviderFilter.allCases, id: \.self) { provider in
                    if provider == viewModel.fediverseProvider {
                        providerButton(provider).buttonStyle(.borderedProminent)
                    } else {
                        providerButton(provider).buttonStyle(.bordered)
                    }
                }
            }
        }
    }

    private func providerButton(_ provider: FediverseProviderFilter) -> some View {
        Button(UiMessages.string(provider.title, locale: nativeUiLocale)) {
            guard provider != viewModel.fediverseProvider else { return }
            viewModel.fediverseProvider = provider
            viewModel.productQueue.enqueue(.init(feed: .fediverse, filter: .provider, value: provider.rawValue))
            onNavigateToTargetPath(viewModel.fediverseRoute(query: viewModel.searchDraft))
        }
        .controlSize(.large)
        .accessibilityIdentifier("fediverse-provider-filter-\(provider.rawValue)")
        .accessibilityAddTraits(provider == viewModel.fediverseProvider ? .isSelected : [])
    }
}

extension NativeSearchSurface {
    @ViewBuilder
    private var results: some View {
        if viewModel.webResults.selected, let client = viewModel.client {
            NativeWebResultsView(results: viewModel.webResults, client: client)
        } else if let limit = viewModel.searchWordLimit {
            Text(UiMessages.string(.sharedSearchWordLimit, parameters: ["max": String(limit)], locale: nativeUiLocale))
        } else if viewModel.searchSections.isEmpty {
            NativeRowsSurface(rows: viewModel.rows, state: viewModel.state) {
                await viewModel.search(query: viewModel.searchDraft)
            }
        } else {
            VStack(alignment: .leading, spacing: Spacing.md) {
                ForEach(viewModel.searchSections) { section in
                    VStack(alignment: .leading, spacing: Spacing.sm) {
                        Text(UiMessages.string(section.title, locale: nativeUiLocale)).font(Typography.headline)
                        if section.opensPublicList {
                            ForEach(section.rows) { row in
                                Button { viewModel.openedSearchList = row } label: {
                                    NativeSurfaceRow(row: row)
                                }
                                .buttonStyle(.plain)
                            }
                        } else if section.detailDestination != nil {
                            ForEach(section.rows) { row in
                                if let match = section.detailMatch(for: row) {
                                    NavigationLink(value: match) { NativeSurfaceRow(row: row) }
                                        .buttonStyle(.plain)
                                } else {
                                    NativeSurfaceRow(row: row)
                                }
                            }
                        } else {
                            NativeRowsSurface(
                                rows: section.rows, state: .loaded, retry: nil, onNavigate: onNavigateToTargetPath
                            )
                        }
                    }
                }
            }
        }
    }

    private func performSearch() {
        searchTask?.cancel()
        searchTask = Task { await viewModel.search(query: viewModel.searchDraft) }
    }
}
