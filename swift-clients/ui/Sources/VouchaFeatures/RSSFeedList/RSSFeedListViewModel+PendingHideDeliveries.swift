import VouchaModels

struct PendingHideDelivery {
    let row: RssFeedListRow
    let storyId: String?
    let preview: StoryRelatedArticles?
    var nextVisibleDeliveryId: String?
}

extension RSSFeedListViewModel {
    /// After a reload only the newly fetched story preview belongs to the current filter.
    func restorePendingStory(_ delivery: PendingHideDelivery) {
        guard let storyId = delivery.storyId else { return }
        storyIdsByItemId[delivery.row.item.id] = storyId
        guard let preview = delivery.preview, storyRelatedArticlesByStoryId[storyId] == nil,
              preview.pagination.hasMore || !preview.pagination.items.isEmpty else { return }
        storyRelatedArticlesByStoryId[storyId] = preview
    }

    func bufferSkippedPendingHideDeliveries(
        page: RssFeedPage,
        visibleRows: [RssFeedListRow],
        skipped: [(index: Int, row: RssFeedListRow)]
    ) {
        let existingDeliveryIds = Set(pagination.items.map(\.deliveryId))
        if let nextPageDeliveryId = visibleRows.first(where: { !existingDeliveryIds.contains($0.deliveryId) })?
            .deliveryId {
            for itemId in Array(skippedPendingHideDeliveriesByItemId.keys) {
                skippedPendingHideDeliveriesByItemId[itemId] = skippedPendingHideDeliveriesByItemId[itemId]?
                    .map { entry in
                        var updated = entry
                        if updated.nextVisibleDeliveryId == nil {
                            updated.nextVisibleDeliveryId = nextPageDeliveryId
                        }
                        return updated
                    }
            }
        }
        let visibleDeliveryIds = Set(visibleRows.map(\.deliveryId))
        for entry in skipped {
            let next = page.results.dropFirst(entry.index + 1).first {
                visibleDeliveryIds.contains($0.id)
            }?.id
            let storyId = entry.row.showsStory ? page.results[entry.index].storyId : nil
            let preview = storyId.flatMap { page.preview(for: $0) }.map {
                StoryRelatedArticles(
                    primaryItemId: entry.row.item.id,
                    items: hydrateStoryItems(
                        ids: $0.itemIds, items: page.rssFeedItems, embeds: page.rssFeedItemEmbeds,
                        thumbnails: page.rssFeedItemThumbnailUrl
                    ),
                    pageInfo: $0.pageInfo
                )
            }
            skippedPendingHideDeliveriesByItemId[entry.row.item.id, default: []].append(
                PendingHideDelivery(row: entry.row, storyId: storyId, preview: preview, nextVisibleDeliveryId: next)
            )
        }
    }
}
