import Foundation
import VouchaAPI
import VouchaCore
import VouchaModels

extension NativeRouteSurfaceViewModel {
    var focusedRssFeedItemId: String? {
        guard destination == .feedNews || destination == .feedPodcasts || destination == .feedVideos else {
            return nil
        }
        guard ["/news", "/podcast-episodes", "/videos"].contains(routeMatch?.path) else {
            return nil
        }
        let value = nativeRouteQueryItems(fromEncodedQuery: routeQuery)["rss_item"]?
            .trimmingCharacters(in: .whitespacesAndNewlines)
        return value?.isEmpty == false ? value : nil
    }

    func closeFocusedItemWithButton(_ id: String) {
        guard focusedRssFeedItem?.id == id, openedRssItemId == id else { return }
        openedRssItemId = nil
        productQueue.enqueue(ProductEvent(closingRssItemWithButton: id))
    }

    func loadFocusedRssFeedItem(client: APIClient, id: String) async throws {
        let epoch = client.sessionEpoch
        func recordVisit() {
            guard client.sessionEpoch == epoch, !Task.isCancelled else { return }
            recordProductSignalOnce("rss-item-view:\(id)", event: ProductEvent(page: .rssFeedItem, id: id))
        }
        let response: RssFeedItemDetailResponse
        do {
            response = try await client.send(.rssFeedItem(id: id))
        } catch {
            recordVisit()
            throw error
        }
        // Batch the visit with the open even when fetching the item takes longer than the queue window.
        recordVisit()
        if response.rssFeedItem.id == id, client.sessionEpoch == epoch, !Task.isCancelled, openedRssItemId != id {
            openedRssItemId = id
            recordProductSignalOnce("rss-item-open:\(id)", event: ProductEvent(openingRssItem: id))
        }
        let thumbnailURL = VouchaURLResolver.absoluteString(
            for: response.rssFeedItemThumbnailUrl?[response.rssFeedItem.id],
            relativeTo: client.baseURL
        )
        let embed = response.rssFeedItemEmbeds?[response.rssFeedItem.id]
        focusedRssFeedItem = response.rssFeedItem.replacingThumbnailURL(thumbnailURL).applyingEmbed(embed)
        focusedRssFeedItemContentHtml = response.contentHtml
        focusedRssFeedItemElection = response.rssFeedItemElection
        focusedRssFeedItemBookmarks = response.bookmarks?[response.rssFeedItem.id] ?? [:]
        if destination == .feedNews, focusedRssFeedItem?.playbackKind == .unavailable,
           isSignedIn, let currentUserId, !currentUserId.isEmpty,
           client.sessionEpoch == epoch,
           response.rssFeedItem.id == id, focusedRssFeedItemBookmarks["hide"] != true {
            articleReadBookmark = ArticleReadBookmark(
                client: client, viewerId: currentUserId, itemId: id, isRead: focusedRssFeedItemBookmarks["read"] == true
            )
        }
        focusedRssFeedItemVote = response.electionVote?.choice ?? response.rssFeedItemElection?.myVote
        focusedHackerNewsReferences = response.rssFeedItemHackerNewsReferences?[response.rssFeedItem.id]
        focusedRssFeedItemEmbed = embed
    }
}
