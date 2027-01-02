import SwiftUI
import VouchaCore
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

extension RSSFeedListView {
    @ViewBuilder
    func storyRelatedArticlesView(for row: RssFeedListRow, primaryPosition: Int = 0) -> some View {
        let item = row.item
        if let related = presentedStory(for: row) {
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
                ForEach(Array(visiblePeers.enumerated()), id: \.element.id) { position, peer in
                    rssFeedArticleCard(peer)
                        .readerItem(peer.id, position: primaryPosition + position + 1)
                    #if DEBUG && os(iOS)
                        .onAppear { VouchaLogger(category: "RSSFeedListView").info("Related article appeared") }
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

    private func presentedStory(for row: RssFeedListRow) -> StoryRelatedArticles? {
        guard row.showsStory, let related = viewModel.relatedArticles(rssFeedItemId: row.item.id),
              related.pagination.hasMore || related.pagination.items.contains(where: {
                  !viewModel.hiddenItemIds.contains($0.id)
              }) else { return nil }
        return related
    }

    private func toggleRelatedArticles(_ related: StoryRelatedArticles) {
        related.isExpanded.toggle()
        #if DEBUG && os(iOS)
            let logger = VouchaLogger(category: "RSSFeedListView")
            if viewModel.relatedArticles(rssFeedItemId: related.primaryItemId) !== related {
                logger.info("Related articles button toggled a replaced story")
            } else if related.isExpanded {
                logger.info("Related articles button requested expansion")
            } else {
                logger.info("Related articles button requested collapse")
            }
        #endif
    }

    func rssFeedArticleCard(_ item: RssFeedItem) -> some View {
        let inline = viewModel.inlineMode && viewModel.contentType == .news
        return VStack(alignment: .leading) {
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
                showsDescription: !inline,
                onToggleSaved: isSignedIn ? {
                    _ = Task<Void, Never> { await viewModel.toggleSave(rssFeedItemId: item.id) }
                } : nil,
                onToggleHidden: isSignedIn ? {
                    _ = Task<Void, Never> { await viewModel.toggleHide(rssFeedItemId: item.id) }
                } : nil,
                apiBaseURL: viewModel.apiBaseURL
            )
            if inline {
                InlineArticle(
                    id: item.id, html: viewModel.articleHtml[item.id],
                    summary: item.displayDescription, reader: viewModel.reader, scroll: scroll
                )
            }
            HackerNewsReferencesView(references: viewModel.hackerNewsReferencesByItemId[item.id])
        }
    }
}
