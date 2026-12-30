import SwiftUI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

#if DEBUG && os(iOS)
    import os

    /// The launch artifact collects default-level events. Keep these markers static and free of article data.
    private let relatedArticleLog = Logger(subsystem: "ai.voucha", category: "RSSFeedListView")
#endif

extension RSSFeedListView {
    @ViewBuilder
    func storyRelatedArticlesView(for row: RssFeedListRow) -> some View {
        let item = row.item
        if row.showsStory, let related = viewModel.relatedArticles(rssFeedItemId: item.id),
           related.pagination.hasMore || related.pagination.items.contains(where: {
               !viewModel.hiddenItemIds.contains($0.id)
           }) {
            let visiblePeers = related.pagination.items.filter { !viewModel.hiddenItemIds.contains($0.id) }
            Button {
                toggleRelatedArticles(related)
            } label: {
                Label(
                    UiMessages.string(UiMessage(
                        related.pagination
                            .hasMore ? .nativeCommonRelatedArticlesMore : .nativeCommonRelatedArticles,
                        numberParameters: ["count": Double(visiblePeers.count)]
                    ), locale: nativeUiLocale),
                    systemImage: related.isExpanded ? "chevron.up" : "chevron.down"
                )
            }
            .buttonStyle(.bordered)
            .accessibilityIdentifier("story-related-\(item.id)")
            if related.isExpanded {
                ForEach(visiblePeers) { peer in
                    rssFeedArticleCard(peer)
                    #if DEBUG && os(iOS)
                        .onAppear { relatedArticleLog.notice("Related article appeared") }
                    #endif
                    if let embed = viewModel.embedsByItemId[peer.id] {
                        ProviderEmbedPreview(embed: embed)
                            .readerLink(.article(peer.id))
                    }
                }
                if related.pagination.hasMore {
                    Button {
                        _ = Task<Void, Never> { await viewModel.loadMoreStoryArticles(rssFeedItemId: item.id) }
                    } label: {
                        if related.pagination.isLoading {
                            ProgressView()
                        } else {
                            Text(UiMessages.string(
                                related.pagination
                                    .lastError == nil ? .nativeSwiftCommonLoadMore : .nativeCommonRetry,
                                locale: nativeUiLocale
                            ))
                        }
                    }
                    .disabled(related.pagination.isLoading)
                    .accessibilityIdentifier("story-load-more-\(item.id)")
                }
            }
        }
    }

    private func toggleRelatedArticles(_ related: StoryRelatedArticles) {
        related.isExpanded.toggle()
        #if DEBUG && os(iOS)
            if viewModel.relatedArticles(rssFeedItemId: related.primaryItemId) !== related {
                relatedArticleLog.notice("Related articles button toggled a replaced story")
            } else if related.isExpanded {
                relatedArticleLog.notice("Related articles button requested expansion")
            } else {
                relatedArticleLog.notice("Related articles button requested collapse")
            }
        #endif
    }

    func rssFeedArticleCard(_ item: RssFeedItem) -> some View {
        VStack(alignment: .leading) {
            RssFeedItemCard(
                item: item, variant: .compact,
                election: viewModel.election(for: item.id), myVote: viewModel.myVotesByItemId[item.id],
                canCreateVote: canVote,
                onVote: isSignedIn ? { choice in
                    _ = Task<Void, Never> { await viewModel.vote(rssFeedItemId: item.id, choice: choice) }
                } : nil,
                onSignedOutTap: isSignedIn ? nil : showSignIn,
                isSaved: viewModel.isSaved(rssFeedItemId: item.id),
                isHidden: viewModel.isHidden(rssFeedItemId: item.id),
                onToggleSaved: isSignedIn ? {
                    _ = Task<Void, Never> { await viewModel.toggleSave(rssFeedItemId: item.id) }
                } : nil,
                onToggleHidden: isSignedIn ? {
                    _ = Task<Void, Never> { await viewModel.toggleHide(rssFeedItemId: item.id) }
                } : nil,
                apiBaseURL: viewModel.apiBaseURL
            )
            HackerNewsReferencesView(references: viewModel.hackerNewsReferencesByItemId[item.id])
        }
    }
}
