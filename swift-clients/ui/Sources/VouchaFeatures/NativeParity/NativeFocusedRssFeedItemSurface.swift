import SwiftUI
import VouchaCore
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

struct NativeFocusedRssFeedItemSurface: View {
    @Environment(\.locale) private var nativeUiLocale
    @Environment(\.dismiss) private var dismiss
    @Environment(\.isPresented) private var isPresented
    private let returnToFeed: (() -> Void)?
    @Bindable var viewModel: NativeRouteSurfaceViewModel
    let playbackController: PodcastPlaybackController?
    let currentUserId: String?
    @AccessibilityFocusState private var articleFocused: Bool

    init(
        viewModel: NativeRouteSurfaceViewModel,
        playbackController: PodcastPlaybackController?,
        currentUserId: String? = nil,
        returnToFeed: (() -> Void)? = nil
    ) {
        self.returnToFeed = returnToFeed
        self.viewModel = viewModel
        self.playbackController = playbackController
        self.currentUserId = currentUserId
    }

    var body: some View {
        switch viewModel.state {
        case .loading, .idle:
            ProgressView()
                .frame(maxWidth: .infinity)
                .padding(.vertical, Spacing.xl)
        case let .error(error):
            ErrorStateView(error: error) {
                await viewModel.load()
            }
        case .loaded:
            if let item = viewModel.focusedRssFeedItem {
                focusedContent(item)
                    .environment(\.readerQueue, viewModel.productQueue)
                    .task(id: viewModel.articleReadBookmark.map(ObjectIdentifier.init)) {
                        guard let bookmark = viewModel.articleReadBookmark, bookmark.viewerId == currentUserId else {
                            return
                        }
                        await bookmark.open()
                    }
            } else {
                EmptyStateView(
                    icon: "exclamationmark.triangle",
                    title: .message(.nativeSwiftRebasedRouteSurfacesRssItemUnavailable),
                    message: .message(.nativeSwiftRebasedRouteSurfacesRssItemUnavailableMessage)
                )
            }
        }
    }

    @ViewBuilder
    private func readAction(_ bookmark: ArticleReadBookmark) -> some View {
        if bookmark.isRead, bookmark.canEdit {
            Button(UiMessages.string(.sharedReadBookmarkMarkUnread, locale: nativeUiLocale)) {
                bookmark.unreadTask = Task {
                    await bookmark.markUnread()
                    if !bookmark.isRead { articleFocused = true }
                }
            }
            .disabled(bookmark.isSaving)
            .accessibilityIdentifier("focused-rss-mark-unread")
        }
        if let refusal = bookmark.refusal {
            ArticleReadWarning(feedback: refusal, locale: nativeUiLocale)
        }
    }

    private func focusedContent(_ item: RssFeedItem) -> some View {
        VStack(alignment: .leading, spacing: Spacing.md) {
            doneButton(for: item.id)
            RssFeedItemCard(
                item: item,
                variant: .expanded,
                election: viewModel.focusedRssFeedItemElection,
                myVote: viewModel.focusedRssFeedItemVote,
                isSaved: viewModel.focusedRssFeedItemBookmarks["save"] == true,
                isHidden: viewModel.focusedRssFeedItemBookmarks["hide"] == true,
                showsDescription: false,
                apiBaseURL: viewModel.client?.baseURL ?? AppConfig.shared.baseURL
            )
            .accessibilityFocused($articleFocused)
            if let embed = viewModel.focusedRssFeedItemEmbed {
                ProviderEmbedPreview(embed: embed)
                    .readerLink(.article(item.id))
            }
            HackerNewsReferencesView(references: viewModel.focusedHackerNewsReferences, expanded: true)
                .readerLink(.references(.rssFeedItem, item.id))
            distributionActions(for: item)
            if let bookmark = viewModel.articleReadBookmark, bookmark.viewerId == currentUserId {
                readAction(bookmark)
            }

            NativeHtmlContent(
                html: viewModel.focusedRssFeedItemContentHtml,
                fallback: item.displayDescription
            )

            bookmarkLabels

            playbackAccessory(for: item)
                .readerLink(.article(item.id))

            if viewModel.focusedRssFeedItemEmbed?.validatedSourceURL == nil,
               let externalURLString = item.externalURLString,
               let externalURL = URL(string: externalURLString) {
                Link(destination: externalURL) {
                    Label(
                        UiMessages.string(.nativeSwiftPodcastPlaybackOpenSource, locale: nativeUiLocale),
                        systemImage: "arrow.up.right.square"
                    )
                }
                .readerLink(.article(item.id))
            }

        }
    }

    @ViewBuilder
    private func distributionActions(for item: RssFeedItem) -> some View {
        if let client = viewModel.client, let currentUserId {
            HStack {
                Spacer()
                FollowerDistributionActions(
                    client: client,
                    currentUserId: currentUserId,
                    target: .rssFeedItem(item.id)
                )
            }
        }
    }

    @ViewBuilder
    private func playbackAccessory(for item: RssFeedItem) -> some View {
        switch item.playbackKind {
        case .embedOnlyVideo:
            if viewModel.focusedRssFeedItemEmbed?.approvedPlayback == nil {
                Text(UiMessages.string(.nativeSwiftRssFeedPlaybackVideoUnavailable, locale: nativeUiLocale))
                    .font(Typography.caption)
                    .foregroundStyle(Colors.secondaryLabel)
            }
        case .audio:
            if let playbackController {
                RSSFeedPlaybackAccessoryView(
                    item: item,
                    isCurrentItem: playbackController.isCurrentItem(item),
                    isPlaying: playbackController.isCurrentItem(item) && playbackController.isPlaying,
                    onPlayPauseTap: {
                        Task { await playbackController.togglePlayback(for: item) }
                    },
                    showsSourceLink: false
                )
            }
        case .externalAudio, .unavailable:
            EmptyView()
        }
    }
}

private extension NativeFocusedRssFeedItemSurface {
    @ViewBuilder
    var bookmarkLabels: some View {
        if viewModel.focusedRssFeedItemBookmarks["save"] == true {
            Label(
                UiMessages.string(.nativeSwiftDesignSystemSaved, locale: nativeUiLocale),
                systemImage: "bookmark.fill"
            )
            .accessibilityIdentifier("focused-rss-item-saved")
        }
        if viewModel.focusedRssFeedItemBookmarks["hide"] == true {
            Label(
                UiMessages.string(.nativeSwiftRebasedRouteSurfacesHidden, locale: nativeUiLocale),
                systemImage: "eye.slash.fill"
            )
            .accessibilityIdentifier("focused-rss-item-hidden")
        }
    }
}

private extension NativeFocusedRssFeedItemSurface {
    @ViewBuilder
    func doneButton(for id: String) -> some View {
        if isPresented || returnToFeed != nil {
            Button(UiMessages.string(.nativeSwiftCommonDone, locale: nativeUiLocale)) {
                viewModel.closeFocusedItemWithButton(id)
                if isPresented { dismiss() } else { returnToFeed?() }
            }
            .accessibilityIdentifier("focused-rss-done")
        }
    }
}
