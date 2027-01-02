import SwiftUI
import VouchaCore
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

public struct PostsListView: View {
    @Environment(\.locale)
    var nativeUiLocale
    @Bindable
    public var viewModel: PostsListViewModel
    public let timeRangeOptions: [PostTimeRange]
    @State var filterQueues = ReaderEventQueues()
    var filterQueue: ProductEventQueue? {
        filterQueues.resolve(client: isSignedIn ? viewModel.client : nil)
    }

    public let isSignedIn: Bool
    public let canVote: Bool
    public let currentUserId: String?
    public let hideDownCount: Bool
    public let showSignIn: (() -> Void)?
    public let isStaffViewer: Bool
    public let onNavigate: ((String) -> Void)?

    public init(
        viewModel: PostsListViewModel,
        timeRangeOptions: [PostTimeRange] = PostTimeRange.listOptions,
        isSignedIn: Bool = true,
        canVote: Bool? = nil,
        currentUserId: String? = nil,
        hideDownCount: Bool = false,
        showSignIn: (() -> Void)? = nil,
        isStaffViewer: Bool = false,
        onNavigate: ((String) -> Void)? = nil
    ) {
        self.viewModel = viewModel
        self.timeRangeOptions = timeRangeOptions
        self.isSignedIn = isSignedIn
        self.canVote = canVote ?? isSignedIn
        self.currentUserId = currentUserId
        self.hideDownCount = hideDownCount
        self.showSignIn = showSignIn
        self.isStaffViewer = isStaffViewer
        self.onNavigate = onNavigate
    }

    public var body: some View {
        Group {
            VStack(spacing: Spacing.sm) {
                scopeHeader
                if viewModel.items.isEmpty || viewModel.holdsAnotherAccountsList(than: currentUserId) {
                    emptyOrLoadingView
                } else {
                    loadedListView
                }
            }
        }
        .toolbar {
            if viewModel.isHackerNewsFilterVisible {
                Toggle(
                    UiMessages.string(.sharedHackerNewsFilterLabel, locale: nativeUiLocale),
                    isOn: $viewModel.hasHackerNewsReferences.recordingFilter(
                        .hackerNews, feed: .posts, queue: filterQueue
                    ) { $0 ? "1" : "0" }
                )
            }
        }
        .navigationTitle(UiMessages.string(titleKey, locale: nativeUiLocale))
        .trackingImpressions(viewModel.isFeed ? .feedPosts : .posts, query: [
            currentUserId, viewModel.feedType, viewModel.filter.rawValue, viewModel.timeRange?.rawValue,
            String(viewModel.hasHackerNewsReferences)
        ])
        .environment(\.readerQueue, filterQueue)
        .task { await viewModel.refreshHackerNewsReferencesVisibility() }
        .task(id: Self.reloadIdentity(accountId: currentUserId, isStaffViewer: isStaffViewer)) {
            await viewModel.reload(accountId: currentUserId)
        }
        .refreshable { await viewModel.refresh() }
        .emailVerificationRecovery(
            client: viewModel.client,
            gate: viewModel.emailVerificationGate
        )
    }
}

private extension PostsListView {
    var loadedListView: some View {
        List {
            postFilters
                .listRowSeparator(.hidden)
            ForEach(Array(viewModel.pagination.items.enumerated()), id: \.element.id) { position, delivery in
                let post = delivery.post
                if let share = delivery.share {
                    FeedShareByline(
                        share: share, deliveryId: delivery.shareId, viewerId: isSignedIn ? currentUserId : nil,
                        reports: viewModel.noteReports
                    )
                }
                PostCard(
                    post: post,
                    authorName: AccountNamePresentation.cardAuthor(of: post),
                    imageConfig: AppConfig(
                        baseURL: viewModel.client.baseURL,
                        imageBaseURL: viewModel.client.imageBaseURL
                    ),
                    variant: .compact,
                    myVote: viewModel.myVotesByPostId[post.id],
                    canCreateVote: canVote,
                    onVote: isSignedIn
                        ? { choice in
                            Task { await viewModel.vote(postId: post.id, choice: choice) }
                        }
                        : nil,
                    onSignedOutTap: isSignedIn ? nil : showSignIn,
                    hideDownCount: hideDownCount,
                    isSaved: viewModel.isSaved(postId: post.id),
                    isHidden: viewModel.isHidden(postId: post.id),
                    onToggleSaved: isSignedIn ?
                        { _ = Task<Void, Never> { await viewModel.toggleSave(postId: post.id) } } : nil,
                    onToggleHidden: isSignedIn ?
                        { _ = Task<Void, Never> { await viewModel.toggleHide(postId: post.id) } } : nil,
                    currentUserId: currentUserId,
                    isStaffViewer: isStaffViewer,
                    onViewAppeals: onNavigate.map { navigate in { navigate("/my/appeals") } }
                )
                .readerItem(post.id, position: position)
                if let onNavigate {
                    ExperienceSeriesLatestLinks(
                        post: post, viewerId: currentUserId, isStaffViewer: isStaffViewer, onNavigate: onNavigate
                    )
                }
                HackerNewsReferencesView(references: viewModel.hackerNewsReferencesByPostId[post.id])
                if post.canShowAuthoredMedia(isStaffViewer: isStaffViewer),
                   let embed = viewModel.postEmbedsByPostId[post.id] {
                    ProviderEmbedPreview(embed: embed)
                        .readerLink(.post(post.id, embed))
                }
                if canDistribute(post), let currentUserId {
                    HStack {
                        Spacer()
                        FollowerDistributionActions(
                            client: viewModel.client,
                            currentUserId: currentUserId,
                            target: .post(post.id)
                        )
                    }
                }
            }
            HybridPaginationControl(
                hasMore: viewModel.hasMore,
                isLoading: viewModel.isLoading,
                hasError: viewModel.hasPaginationError,
                automaticLoadingPaused: viewModel.needsManualContinuation
            ) {
                await viewModel.loadNextPage()
            }
            .listRowSeparator(.hidden)
        }
        .readerViewport()
        .listStyle(.plain)
    }

    func canDistribute(_ post: Post) -> Bool {
        canDistributeToFollowers(post, currentUserId: currentUserId, isSignedIn: isSignedIn)
    }
}
