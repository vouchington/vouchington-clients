import SwiftUI
import VouchaCore
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

private enum FollowedItemNavigation: EnvironmentKey {
    static let defaultValue: @MainActor @Sendable (String) -> Void = { _ in }
}

extension EnvironmentValues {
    var openFollowedItem: @MainActor @Sendable (String) -> Void {
        get { self[FollowedItemNavigation.self] }
        set { self[FollowedItemNavigation.self] = newValue }
    }
}

struct FollowedListFeedSection: View {
    @Environment(\.locale)
    private var locale
    @Environment(\.openFollowedItem)
    private var navigate
    @State
    private var expanded = false
    @State
    private var showing: FollowedListEntry?
    @State
    private var feed: FollowedListFeed
    let lists: FollowedLists

    init(lists: FollowedLists) {
        self.lists = lists
        _feed = State(initialValue: FollowedListFeed(session: lists.session))
    }

    var body: some View {
        DisclosureGroup(isExpanded: $expanded) {
            if expanded, feed.session.isCurrent {
                FollowedListFeedRows(feed: feed, showList: { showing = $0 }, navigate: navigate)
                    .task(id: lists.feedVersion) { await feed.reload() }
            }
        } label: {
            Label(
                UiMessages.string(.nativeSwiftRouteMetadataMainFeedNewsYourFeedTitle, locale: locale),
                systemImage: "newspaper"
            )
        }
        .sheet(item: $showing) { entry in
            PublicSearchListView(client: feed.session.client, list: NativeRouteDestinationRow(
                id: entry.listId, icon: "list.bullet", title: .verbatim(entry.listName), detail: .verbatim("")
            ), viewerId: feed.session.viewerId) { following in
                if let list = lists.pages.items.first(where: { $0.id == entry.listId })?.list {
                    lists.applyDetailChange(list, following: following)
                } else {
                    Task { await lists.reload() }
                }
            }
        }
    }

}

struct FollowedListFeedRows: View {
    @Environment(\.locale)
    private var locale
    @AccessibilityFocusState private var focusedCard: String?
    @Bindable var feed: FollowedListFeed
    let showList: (FollowedListEntry) -> Void
    let navigate: (String) -> Void

    var body: some View {
        let pages = feed.pages
        return LazyVStack(alignment: .leading, spacing: Spacing.sm) {
            Toggle(UiMessages.string(.sharedNewsReadingViewInline, locale: locale), isOn: $feed.inline)
            ForEach(pages.items) { row in
                Button { showList(row.entry) } label: { Text(verbatim: row.entry.listName) }
                Button { navigate(row.entry.path) } label: { card(row) }
                    .buttonStyle(.plain)
                    .accessibilityFocused($focusedCard, equals: row.id)
                if feed.inline, case let .article(item) = row.content {
                    NativeHtmlContent(html: row.articleHtml, fallback: item.displayDescription)
                }
                if row.read {
                    Button(UiMessages.string(.sharedReadBookmarkMarkUnread, locale: locale)) {
                        Task {
                            await feed.markUnread(row)
                            if feed.session.isCurrent,
                               feed.pages.items.contains(where: { $0.id == row.id && !$0.read }) {
                                focusedCard = row.id
                            }
                        }
                    }
                    .disabled(!feed.canEdit || feed.pending.contains(row.entry.entityId))
                    if feed.failures.contains(row.entry.entityId) {
                        Text(UiMessages.string(.nativeSwiftCommunityStatusActionFailed, locale: locale))
                    }
                }
                Divider()
            }
            HybridPaginationControl(
                hasMore: pages.hasMore, isLoading: pages.isLoading, hasError: pages.lastError != nil,
                automaticLoadingPaused: pages.needsManualContinuation
            ) { await feed.loadMore() }
            if pages.hasLoadedPage, !pages.hasMore, pages.lastError == nil {
                if pages.items.isEmpty {
                    Text(UiMessages.string(.nativeSwiftEmptyStateNoListItems, locale: locale))
                } else {
                    Image(systemName: "checkmark.circle")
                }
            }
        }
    }

    @ViewBuilder
    private func card(_ row: FollowedFeedRow) -> some View {
        let client = feed.session.client
        switch row.content {
        case let .article(item):
            RssFeedItemCard(
                item: item,
                variant: feed.inline ? .expanded : .compact,
                election: row.articleElection,
                myVote: row.articleVote ?? row.articleElection?.myVote ?? item.election?.myVote,
                canCreateVote: false,
                showsDescription: !feed.inline,
                apiBaseURL: client.baseURL
            )
        case let .post(post):
            PostCard(
                post: post,
                authorName: AccountNamePresentation.cardAuthor(of: post),
                imageConfig: AppConfig(baseURL: client.baseURL, imageBaseURL: client.imageBaseURL),
                variant: feed.inline ? .expanded : .compact,
                myVote: post.election?.myVote,
                canCreateVote: false,
                currentUserId: feed.session.viewerId
            )
        }
    }
}
