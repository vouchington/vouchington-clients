import SwiftUI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

public struct RSSFeedListView: View {
    @Environment(\.locale)
    var nativeUiLocale
    @Bindable
    public var viewModel: RSSFeedListViewModel
    @Bindable
    public var playbackController: PodcastPlaybackController
    @State var scroll = InlineScrollIntent()
    @Environment(\.scenePhase)
    private var phase
    @State var filterQueues = ReaderEventQueues()
    var filterQueue: ProductEventQueue? {
        filterQueues.resolve(client: isSignedIn ? viewModel.client : nil)
    }

    public let isSignedIn: Bool
    public let canVote: Bool
    public let currentUserId: String?
    public let showSignIn: (() -> Void)?
    @State
    var storyDiscussionDestination: StoryDiscussionDestination?

    public init(
        viewModel: RSSFeedListViewModel,
        playbackController: PodcastPlaybackController,
        isSignedIn: Bool = true,
        canVote: Bool? = nil,
        currentUserId: String? = nil,
        showSignIn: (() -> Void)? = nil
    ) {
        self.viewModel = viewModel
        self.playbackController = playbackController
        self.isSignedIn = isSignedIn
        self.canVote = canVote ?? isSignedIn
        self.currentUserId = currentUserId
        self.showSignIn = showSignIn
    }

    public var body: some View {
        let viewer = RSSFeedListViewModel.Viewer(isSignedIn: isSignedIn, userId: currentUserId)
        Group {
            if viewModel.items.isEmpty {
                emptyOrLoadingView
            } else {
                trackingInlineScroll(loadedListView)
            }
        }
        .toolbar {
            if isSignedIn, viewModel.contentType == .news, viewModel.feedSource == .your {
                NewsScopePicker(model: viewModel)
            }
            if viewModel.contentType == .news {
                Toggle(
                    UiMessages.string(.sharedNewsReadingViewInline, locale: nativeUiLocale),
                    isOn: $viewModel.inlineMode
                )
                .accessibilityIdentifier("rss-feed-inline")
            }
            if isSignedIn {
                Toggle(
                    UiMessages.string(.sharedReadBookmarkUnreadOnly, locale: nativeUiLocale),
                    isOn: $viewModel.unreadOnly
                )
                .accessibilityIdentifier("rss-feed-unread-only")
            }
            if viewModel.isHackerNewsFilterVisible {
                Toggle(
                    UiMessages.string(.sharedHackerNewsFilterLabel, locale: nativeUiLocale),
                    isOn: $viewModel.hasHackerNewsReferences.recordingFilter(
                        .hackerNews, feed: viewModel.contentType.eventFeed, queue: filterQueue
                    ) { $0 ? "1" : "0" }
                )
            }
        }
        .navigationTitle(UiMessages.string(navigationTitle, locale: nativeUiLocale))
        .trackingImpressions(viewModel.feedSource == .your ? .feedNews : .news, query: [
            currentUserId, viewModel.contentType.mediaType, viewModel.newsScope.rawValue, String(viewModel.unreadOnly),
            String(viewModel.hasHackerNewsReferences)
        ])
        .environment(\.readerQueue, filterQueue)
        .task { await viewModel.refreshHackerNewsReferencesVisibility() }
        .task(id: viewer) {
            await viewModel.load(for: viewer)
            await viewModel.startReader()
        }
        .onChange(of: viewModel.inlineMode) { _, active in
            if active {
                Task { await viewModel.startReader() }
            } else {
                viewModel.stopReader()
            }
        }
        .onDisappear { viewModel.stopReader() }
        .onChange(of: phase) { _, next in
            if next != .active { viewModel.reader?.flush() }
        }
        .refreshable { await viewModel.refresh() }
        .navigationDestination(item: $storyDiscussionDestination) { destination in
            storyDiscussionDestinationView(destination)
        }
        .emailVerificationRecovery(
            client: viewModel.client,
            gate: viewModel.emailVerificationGate
        )
    }

    @ViewBuilder
    private var emptyOrLoadingView: some View {
        switch viewModel.state {
        case .loading:
            LoadingView()
        case let .error(error):
            ErrorStateView(error: error) {
                await viewModel.refresh()
            }
        default:
            if viewModel.hasMore {
                // The view model already followed `has_next_page` through several empty pages.
                // Keep the feed reachable instead of showing a terminal empty state.
                Button(UiMessages.string(.nativeSwiftCommonLoadMore, locale: nativeUiLocale)) {
                    Task { await viewModel.loadNextPage() }
                }
                .buttonStyle(.bordered)
                .frame(maxWidth: .infinity, maxHeight: .infinity)
                .accessibilityIdentifier("rss-feed-load-more")
            } else {
                EmptyStateView(
                    icon: "tray",
                    title: viewModel.contentType.emptyTitle,
                    message: viewModel.newsScope == .communities && !viewModel.unreadOnly && !viewModel
                        .hasHackerNewsReferences
                        ? .message(.sharedFeedEmptyFollowCommunities) : viewModel.contentType.emptyMessage
                )
            }
        }
    }

}

private extension RSSFeedListView {
    var navigationTitle: UiMessageKey {
        switch viewModel.contentType {
        case .news: .nativeSwiftNavigationTitlesNews
        case .video: .nativeSwiftNavigationTitlesVideos
        case .podcast: .nativeSwiftNavigationTitlesPodcasts
        }
    }
}
