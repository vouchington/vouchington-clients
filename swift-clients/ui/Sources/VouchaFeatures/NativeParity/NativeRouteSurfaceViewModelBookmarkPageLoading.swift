import Foundation
import VouchaAPI
import VouchaLocalization
import VouchaModels

extension NativeRouteSurfaceViewModel {
    func loadBookmarkCollectionPage(
        _ collection: NativeBookmarkCollection,
        client: APIClient,
        after: String?,
        rankOffset: Int,
        excluding existingIds: Set<String>
    ) async throws -> NativeBookmarkPage {
        switch collection.kind {
        case .posts:
            try await loadPostBookmarkPage(
                collection, client: client, after: after, rankOffset: rankOffset, excluding: existingIds
            )
        case .rssFeedItems:
            try await loadFeedItemBookmarkPage(
                collection, client: client, after: after, rankOffset: rankOffset, excluding: existingIds
            )
        case .rssFeeds:
            try await loadFeedBookmarkPage(
                collection, client: client, after: after, rankOffset: rankOffset, excluding: existingIds
            )
        case .generic, .users:
            try await loadGenericBookmarkPage(
                collection, client: client, after: after, rankOffset: rankOffset, excluding: existingIds
            )
        }
    }

    private func loadPostBookmarkPage(
        _ collection: NativeBookmarkCollection,
        client: APIClient,
        after: String?,
        rankOffset: Int,
        excluding existingIds: Set<String>
    ) async throws -> NativeBookmarkPage {
        let response: BookmarkedPostsResponse<NativePostSummary> = try await client.nativeBookmarkPage(
            collection.route,
            after: after
        )
        let rows = distinctNew(response.results, excluding: existingIds, id: \.id).enumerated().map { rank, post in
            bookmarkedPostRow(post, collection: collection, rank: rankOffset + rank)
        }
        return NativeBookmarkPage(
            rows: rows,
            pageInfo: response.pageInfo,
            embedsByEntityId: response.postLinkEmbeds ?? [:]
        )
    }

    private func loadFeedItemBookmarkPage(
        _ collection: NativeBookmarkCollection,
        client: APIClient,
        after: String?,
        rankOffset: Int,
        excluding existingIds: Set<String>
    ) async throws -> NativeBookmarkPage {
        let response: NativeBookmarkedRssFeedItemsResponse = try await client.nativeBookmarkPage(
            collection.route,
            after: after
        )
        let rows = distinctNew(response.results, excluding: existingIds, id: \.id).enumerated().map { rank, item in
            NativeBookmarkRow(
                entityType: collection.entityType,
                entityId: item.id,
                icon: itemIcon(for: item.mediaType),
                title: bookmarkedFeedItemTitle(item),
                detail: bookmarkedFeedItemDetail(item),
                destination: .path(NativeBookmarkRow.rssItemPath(id: item.id, mediaType: item.mediaType)),
                inverseAction: collection.inverseAction,
                rank: rankOffset + rank
            )
        }
        return NativeBookmarkPage(
            rows: rows,
            pageInfo: response.pageInfo,
            embedsByEntityId: response.rssFeedItemEmbeds ?? [:]
        )
    }

    private func loadFeedBookmarkPage(
        _ collection: NativeBookmarkCollection,
        client: APIClient,
        after: String?,
        rankOffset: Int,
        excluding existingIds: Set<String>
    ) async throws -> NativeBookmarkPage {
        let response: NativeRssFeedsPageResponse = try await client.nativeBookmarkPage(collection.route, after: after)
        let rows = distinctNew(response.results, excluding: existingIds, id: \.id).enumerated().map { rank, feed in
            bookmarkedFeedRow(feed, collection: collection, rank: rankOffset + rank)
        }
        return NativeBookmarkPage(rows: rows, pageInfo: response.pageInfo)
    }

    private func loadGenericBookmarkPage(
        _ collection: NativeBookmarkCollection,
        client: APIClient,
        after: String?,
        rankOffset: Int,
        excluding existingIds: Set<String>
    ) async throws -> NativeBookmarkPage {
        let response: NativeGenericListResponse = try await client.nativeBookmarkPage(collection.route, after: after)
        let rows = distinctNew(response.results, excluding: existingIds, id: \.id).enumerated().map { rank, result in
            bookmarkedGenericRow(
                response.hydratedEntity(for: result),
                response: response,
                collection: collection,
                rank: rankOffset + rank
            )
        }
        return NativeBookmarkPage(rows: rows, pageInfo: response.pageInfo)
    }

    private func distinctNew<Value>(
        _ values: [Value],
        excluding existingIds: Set<String>,
        id: (Value) -> String
    ) -> [Value] {
        var seenIds = existingIds
        return values.filter { seenIds.insert(id($0)).inserted }
    }

    private func bookmarkedPostRow(
        _ post: NativePostSummary,
        collection: NativeBookmarkCollection,
        rank: Int
    ) -> NativeBookmarkRow {
        let destination: NativeBookmarkRow.Destination = post.postType == .comment
            ? .comment(id: post.id, rootId: post.rootId)
            : .path(NativeBookmarkRow.postPath(type: post.postType, id: post.id, slug: post.slug)
                ?? "/discussion/\(post.id)")
        let title = NormalizedAuthoredText(
            text: post.title,
            declaredLanguage: post.declaredLanguage,
            detectedLanguage: post.linguaRsDetectedLanguage
        )
        return NativeBookmarkRow(
            entityType: collection.entityType,
            entityId: post.id,
            icon: postTypeIcon(for: post.postType),
            title: NativeBookmarkRow.postTitle(type: post.postType, title: post.title),
            detail: AccountNamePresentation.name(post.createdBy?.username, post.createdBy?.displayAccount?.name)
                ?? .message(post.postType.titleKey),
            destination: destination,
            inverseAction: collection.inverseAction,
            rank: rank,
            declaredLanguage: title?.declaredLanguage,
            detectedLanguage: title?.detectedLanguage
        )
    }

    private func bookmarkedFeedRow(
        _ feed: NativeRssFeedSummary,
        collection: NativeBookmarkCollection,
        rank: Int
    ) -> NativeBookmarkRow {
        NativeBookmarkRow(
            entityType: collection.entityType,
            entityId: feed.id,
            icon: "newspaper",
            title: .userContent(feed.title ?? URL(string: feed.rssFeedUrl.url)?.host
                ?? UiMessages.string(.nativeSwiftHouseholdsBookmarksSource, locale: .english)),
            detail: listItemMediaTypeText(feed.feedType),
            destination: .path("/source/\(feed.topic?.slug ?? feed.id)"),
            inverseAction: collection.inverseAction,
            rank: rank
        )
    }

}
