import SwiftUI
import VouchaDesignSystem
import VouchaLocalization

public struct LandingPagesView: View {
    @Environment(\.locale)
    var nativeUiLocale
    @Bindable
    private var viewModel: LandingPagesViewModel

    public init(viewModel: LandingPagesViewModel) {
        self.viewModel = viewModel
    }

    public var body: some View {
        List {
            createSection
            pagesSection
            if viewModel.selectedPage != nil {
                analyticsSection
                detailsSection
                contentSection
            }
            if let conflict = viewModel.itemSaveConflict, let pageID = viewModel.selectedPage?.id {
                Section {
                    Text(UiMessages.string(conflict, locale: nativeUiLocale))
                        .foregroundStyle(Colors.negativeVote)
                    LandingPageDiscardControl(viewModel: viewModel, pageID: pageID, conflict: conflict)
                }
            }
            if let error = viewModel.errorMessage {
                Section {
                    Text(UiMessages.string(error, locale: nativeUiLocale))
                        .foregroundStyle(.red)
                }
            }
        }
        .navigationTitle(UiMessages.string(.nativeSwiftLandingPagesLandingPages, locale: nativeUiLocale))
        .task {
            if case .loaded = viewModel.state { return }
            await viewModel.load()
        }
        .task(id: viewModel.selectedPage?.id) { await viewModel.loadSelectedPageAnalytics() }
        .task(id: viewModel.analyticsPollRequest) { await viewModel.pollPendingAnalytics() }
        .refreshable { await viewModel.reload() }
    }

    private var createSection: some View {
        Section(header: Text(verbatim: UiMessages.string(.nativeSwiftCommonCreate, locale: nativeUiLocale))) {
            TextField(
                UiMessages.string(.nativeSwiftLandingPagesTitle, locale: nativeUiLocale),
                text: $viewModel.newTitle
            )
            TextField(UiMessages.string(.nativeSwiftCommunitiesSlug, locale: nativeUiLocale), text: $viewModel.newSlug)
            TextField(
                UiMessages.string(.nativeSwiftLandingPagesSubtitle, locale: nativeUiLocale),
                text: $viewModel.newSubtitle,
                axis: .vertical
            )
            Button(UiMessages.string(.nativeSwiftLandingPagesCreateLandingPage, locale: nativeUiLocale)) {
                Task { await viewModel.createPage() }
            }
            .disabled(!viewModel.canCreatePage)
        }
    }

    private var pagesSection: some View {
        Section(header: Text(verbatim: UiMessages.string(.nativeSwiftLandingPagesPages, locale: nativeUiLocale))) {
            ForEach(viewModel.pages) { page in
                HStack {
                    Button {
                        Task { await viewModel.selectPage(id: page.id) }
                    } label: {
                        VStack(alignment: .leading, spacing: Spacing.xs) {
                            Text(page.title)
                            Text(UiMessages.string(page.listSubtitle, locale: nativeUiLocale))
                                .font(Typography.caption)
                                .foregroundStyle(Colors.secondaryLabel)
                        }
                    }
                    .disabled(viewModel.isLoading)
                    Spacer()
                    analyticsLink(pageId: page.id, slug: page.slug)
                }
                .buttonStyle(.borderless)
            }
        }
    }

    private func analyticsLink(pageId: String, slug: String) -> some View {
        NavigationLink(
            UiMessages.string(.nativeSwiftLandingPagesAnalytics, locale: nativeUiLocale),
            value: NativeRouteMatch(
                path: "/my/landing-page/\(slug)/analytics",
                template: "/my/landing-page/:slug/analytics",
                params: ["slug": slug, "landingPageId": pageId]
            )
        )
    }

    private var analyticsSection: some View {
        LandingPageAnalyticsSection(viewModel: viewModel)
    }

    private var detailsSection: some View {
        Section(header: Text(verbatim: UiMessages.string(.nativeSwiftLandingPagesDetails, locale: nativeUiLocale))) {
            if let page = viewModel.selectedPage {
                analyticsLink(pageId: page.id, slug: viewModel.persistedMetadataBaseline.slug)
            }
            TextField(UiMessages.string(.nativeSwiftLandingPagesTitle, locale: nativeUiLocale), text: $viewModel.title)
            TextField(UiMessages.string(.nativeSwiftCommunitiesSlug, locale: nativeUiLocale), text: $viewModel.slug)
            TextField(
                UiMessages.string(.nativeSwiftLandingPagesSubtitle, locale: nativeUiLocale),
                text: $viewModel.subtitle,
                axis: .vertical
            )
            Button(UiMessages.string(.nativeSwiftLandingPagesSavePageDetails, locale: nativeUiLocale)) {
                Task { await viewModel.saveDetails() }
            }
            .disabled(viewModel.isLoading)
            if viewModel.selectedPage?.isDefault == false {
                Button(UiMessages.string(.nativeSwiftLandingPagesMakeDefault, locale: nativeUiLocale)) {
                    Task { await viewModel.setDefault() }
                }
                .disabled(viewModel.isLoading)
            }
            Button(UiMessages.string(.nativeSwiftCommonDelete, locale: nativeUiLocale), role: .destructive) {
                Task { await viewModel.deleteSelectedPage() }
            }
            .disabled(viewModel.isLoading)
        }
        .disabled(viewModel.isLoading)
    }

    private var contentSection: some View {
        LandingPageContentSection(viewModel: viewModel, locale: nativeUiLocale)
    }
}

private extension LandingPage {
    var listSubtitle: UiVerbatimText {
        .joined(
            [
                .verbatim(slug),
                isDefault ? .message(.nativeSwiftLandingPagesDefaultPage) : nil,
                subtitle.map(UiVerbatimText.verbatim)
            ]
            .compactMap { $0 }
        )
    }
}

struct LandingPageDiscardControl: View {
    @Environment(\.locale)
    var locale
    @Bindable var viewModel: LandingPagesViewModel
    let pageID: String
    let conflict: UiMessageKey

    var body: some View {
        let label = UiMessages.string(.nativeLandingPagesDiscardAndReload, locale: locale)
        Button(label) { viewModel.confirmingItemDiscard = true }
            .disabled(viewModel.isLoading)
            .confirmationDialog(
                UiMessages.string(.sharedLandingPageEditorLeaveTitle, locale: locale),
                isPresented: $viewModel.confirmingItemDiscard,
                titleVisibility: .visible
            ) {
                Button(label, role: .destructive) {
                    viewModel.confirmingItemDiscard = false
                    Task { await viewModel.discardItemEditsAndReload(pageID: pageID) }
                }
                Button(UiMessages.string(.commonCancel, locale: locale), role: .cancel) {
                    viewModel.confirmingItemDiscard = false
                }
            } message: {
                Text(UiMessages.string(conflict, locale: locale))
            }
    }
}
