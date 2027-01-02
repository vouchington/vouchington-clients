import VouchaAPI
import VouchaCore
import VouchaModels

extension RSSFeedListViewModel {
    func loadIfNeeded() async {
        guard let request = pagination.beginInitialPageIfNeeded() else { return }
        await loadFeedPages(startingWith: request)
    }

    func loadNextFeedPage() async {
        guard let request = pagination.beginNextPage() else { return }
        await loadFeedPages(startingWith: request)
    }

    /// Follows `has_next_page: true` through pages that add no rows, up to
    /// the configured reader limit, so an empty or fully filtered page does not
    /// strand the feed on its empty state.
    private func loadFeedPages(startingWith first: CursorPageRequest) async {
        if first.cursor == nil, viewer != nil {
            let epoch = client.sessionEpoch
            let settings = await client.readerPageSettings()
            guard pagination.isCurrent(first), !Task.isCancelled, epoch == client.sessionEpoch else {
                pagination.cancel(first)
                return
            }
            readerPages = settings
            pagination.applyReaderSettings(settings)
        }
        var request = first
        while await loadFeedPage(request), let next = pagination.continueThroughEmptyPage() {
            request = next
        }
    }

    /// Returns true when the page was committed to the feed.
    private func loadFeedPage(_ request: CursorPageRequest) async -> Bool {
        do {
            let revisions = bookmarkRevisions
            var page: RssFeedPage = try await client.send(feedEndpoint(after: request.cursor))
            guard pagination.isCurrent(request) else { return false }
            page.bookmarks = currentBookmarks(page.bookmarks, since: revisions)
            let newItems = mergeSidecarsAndBuildItems(page: page)
            return pagination.complete(
                request,
                items: newItems,
                endCursor: page.pageInfo.endCursor,
                hasNextPage: page.pageInfo.hasNextPage
            )
        } catch let error as VouchaError {
            if Task.isCancelled {
                pagination.cancel(request)
            } else {
                pagination.fail(request, error: error)
            }
        } catch {
            if Task.isCancelled {
                pagination.cancel(request)
            } else {
                pagination.fail(request, error: .api(statusCode: 0, preconditionCode: nil))
            }
        }
        return false
    }

    private func mergeSidecarsAndBuildItems(page: RssFeedPage) -> [RssFeedListRow] {
        receiveArticles(page.rssFeedItemContentHtml, bookmarks: page.bookmarks, limit: page.bookmarkBatchLimit)
        var newItems: [RssFeedListRow] = []
        var skipped: [(index: Int, row: RssFeedListRow)] = []
        for (index, result) in page.results.enumerated() {
            let itemId = result.entityId ?? result.id
            guard let item = page.rssFeedItems[itemId] else { continue }
            let thumbnailURL = VouchaURLResolver.absoluteString(
                for: page.rssFeedItemThumbnailUrl?[itemId],
                relativeTo: apiBaseURL
            )
            let feedItem = item.replacingThumbnailURL(thumbnailURL).applyingEmbed(page.rssFeedItemEmbeds?[itemId])
            let showsStory = result.storyId != nil && result.deliveryType != "share"
            let row = RssFeedListRow(
                deliveryId: result.id, item: feedItem, showsStory: showsStory,
                share: FeedShare(
                    deliveryType: result.deliveryType, sharedById: result.sharedById, users: page.users,
                    note: result.note
                )
            )
            if hiddenItemIds.contains(itemId) {
                if inFlightBookmarkKeys.contains("\(itemId)|hide"), page.bookmarks?[itemId]?["hide"] != true {
                    skipped.append((index, row))
                }
                continue
            }
            if let storyId = result.storyId, showsStory {
                storyIdsByItemId[itemId] = storyId
                if let existing = storyRelatedArticlesByStoryId[storyId], existing.primaryItemId != itemId {
                    mergeStoryPeer(feedItem, into: existing)
                    mergeStoryPreview(storyId: storyId, page: page, into: existing)
                    continue
                }
                if let existing = storyRelatedArticlesByStoryId[storyId] {
                    mergeStoryPreview(storyId: storyId, page: page, into: existing)
                }
                promoteStoryGroupIfPossible(
                    storyId: storyId, itemId: itemId, feedItem: feedItem, page: page, newItems: &newItems
                )
                if let group = storyRelatedArticlesByStoryId[storyId], group.primaryItemId != itemId {
                    continue
                }
            }
            newItems.append(row)
        }
        bufferSkippedPendingHideDeliveries(page: page, visibleRows: newItems, skipped: skipped)
        applyPageSidecars(page)
        return newItems
    }

    private func promoteStoryGroupIfPossible(
        storyId: String,
        itemId: String,
        feedItem: RssFeedItem,
        page: RssFeedPage,
        newItems: inout [RssFeedListRow]
    ) {
        guard storyRelatedArticlesByStoryId[storyId] == nil,
              let preview = page.preview(for: storyId) else { return }
        let peers = hydrateStoryItems(
            ids: preview.itemIds,
            items: page.rssFeedItems, embeds: page.rssFeedItemEmbeds,
            thumbnails: page.rssFeedItemThumbnailUrl
        )
        guard preview.pageInfo.hasNextPage || peers.contains(where: { $0.id != itemId }) else { return }
        let displayedMembers = (pagination.items + newItems).filter {
            $0.showsStory && storyIdsByItemId[$0.item.id] == storyId
        }
        let primaryItemId = displayedMembers.first {
            !hiddenItemIds.contains($0.item.id) && page.bookmarks?[$0.item.id]?["hide"] != true
        }?.item.id ?? itemId
        storyRelatedArticlesByStoryId[storyId] = StoryRelatedArticles(
            primaryItemId: primaryItemId,
            items: displayedMembers.filter { $0.item.id != primaryItemId }.map(\.item) + peers + [feedItem],
            pageInfo: preview.pageInfo
        )
        pagination.remove {
            $0.showsStory && $0.item.id != primaryItemId && storyIdsByItemId[$0.item.id] == storyId
        }
        newItems.removeAll {
            $0.showsStory && $0.item.id != primaryItemId && storyIdsByItemId[$0.item.id] == storyId
        }
    }

    func mergeStoryPeer(_ item: RssFeedItem, into group: StoryRelatedArticles) {
        guard !group.pagination.items.contains(where: { $0.id == item.id }) else { return }
        group.pagination.invalidateRequestsPreservingPage()
        group.pagination.replaceItems(group.pagination.items + [item])
    }

    private func mergeStoryPreview(storyId: String, page: RssFeedPage, into group: StoryRelatedArticles) {
        guard let preview = page.preview(for: storyId) else { return }
        let peers = hydrateStoryItems(
            ids: preview.itemIds,
            items: page.rssFeedItems, embeds: page.rssFeedItemEmbeds,
            thumbnails: page.rssFeedItemThumbnailUrl
        ).filter {
            $0.id != group.primaryItemId && !hiddenItemIds.contains($0.id) &&
                page.bookmarks?[$0.id]?["hide"] != true
        }
        let existingIds = Set(group.pagination.items.map(\.id))
        let newPeers = peers.filter { !existingIds.contains($0.id) }
        let hasNewContinuation = !group.pagination.hasMore && preview.pageInfo.hasNextPage
        guard !newPeers.isEmpty || hasNewContinuation else { return }
        group.pagination.invalidateRequestsPreservingPage()
        if !newPeers.isEmpty {
            group.pagination.replaceItems(group.pagination.items + newPeers)
        }
        if hasNewContinuation {
            group.pagination.restoreContinuation(endCursor: preview.pageInfo.endCursor, hasMore: true)
        }
    }

    private func applyPageSidecars(_ page: RssFeedPage) {
        itemElectionsById.merge(page.rssFeedItemElections ?? [:], uniquingKeysWith: { _, new in new })
        hackerNewsReferencesByItemId.merge(
            page.rssFeedItemHackerNewsReferences ?? [:],
            uniquingKeysWith: { _, new in new }
        )
        embedsByItemId.merge(page.rssFeedItemEmbeds ?? [:], uniquingKeysWith: { _, new in new })
        storyPostIdsByStoryId.merge(page.storyPostIds ?? [:], uniquingKeysWith: { _, new in new })
        applyBookmarkState(from: page.bookmarks)
        mergeVotes(page.electionVotes)
    }

    func mergeVotes(_ electionVotes: [String: ElectionVote]?) {
        guard let electionVotes else { return }
        for (itemId, vote) in electionVotes {
            serverVotesByItemId[itemId] = vote.choice
            if myVotesByItemId[itemId] == nil {
                myVotesByItemId[itemId] = vote.choice
            }
        }
    }
}
