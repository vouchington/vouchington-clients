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
        Group {
            if viewModel.items.isEmpty {
                emptyOrLoadingView
            } else {
                loadedListView
            }
        }
        .toolbar {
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
        .environment(\.readerQueue, filterQueue)
        .task { await viewModel.refreshHackerNewsReferencesVisibility() }
        .task { await viewModel.load() }
        .onChange(of: currentUserId) { _, _ in viewModel.unreadOnly = false }
        .onChange(of: isSignedIn) { _, signedIn in
            if !signedIn { viewModel.unreadOnly = false }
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
                    message: viewModel.contentType.emptyMessage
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
