import Foundation
import VouchaAPI
import VouchaLocalization
import VouchaModels

extension NativeRouteSurfaceViewModel {
    func loadPostPage(client: APIClient, after: String?) async throws -> NativeForwardPage {
        let postTypes = topicPostType ?? destination.flatMap { postTypesFilter(for: $0) }
        let topic = try await topicPostFilter(client: client)
        let query = NativePostBrowseQuery(
            sort: topicPostSort, timeRange: postTimeRangeQueryValue, topic: topic,
            hasHackerNewsReferences: hasHackerNewsReferences && isHackerNewsFilterVisible, postTypes: postTypes
        )
        let response: NativePostFeedResponse = try await client.nativeBrowsePosts(query, after: after)
        let rows = response.results.compactMap { result -> NativeForwardRow? in
            guard let post = response.posts[result.entityId ?? result.id] else { return nil }
            let subtitle = postSubtitle(post: post)
            let title = NormalizedAuthoredText(
                text: post.title,
                declaredLanguage: post.declaredLanguage,
                detectedLanguage: post.linguaRsDetectedLanguage
            )
            var resultRow = forwardRow(
                id: result.id,
                icon: postTypeIcon(for: post.postType),
                title: title?.text ?? post.slug.map(rawText) ?? postTypeText(post.postType),
                detail: hackerNewsDetail(subtitle, references: response.postHackerNewsReferences?[post.id]),
                declaredLanguage: title?.declaredLanguage,
                detectedLanguage: title?.detectedLanguage,
                provenance: post.provenance,
                staffProvenance: post.staffProvenance,
                showsProofBadge: post.showsProofBadge
            )
            resultRow.row.impressionItemId = post.id
            return resultRow
        }
        return NativeForwardPage(rows: rows, pageInfo: response.pageInfo)
    }

    /// Names the author, else the post type.
    private func postSubtitle(post: NativePostSummary) -> UiVerbatimText {
        let author = post.createdBy
        if let name = AccountNamePresentation.name(author?.username, author?.displayAccount?.name) {
            return appText(.nativeSwiftRouteSurfaceByUser, textParameters: ["user": name])
        }
        return postTypeText(post.postType)
    }

    func loadRssFeedItemPage(client: APIClient, after: String?) async throws -> NativeForwardPage {
        let mediaType: String? = switch destination {
        case .feedNews: "article"
        case .feedPodcasts: "audio"
        case .feedVideos: "video"
        default: nil
        }
        let endpoint = routeMatch?.path.hasPrefix("/feed/") == false
            ? Endpoint.allRssFeedItems(
                after: after,
                limit: 10,
                mediaType: mediaType,
                hasHackerNewsReferences: hasHackerNewsReferences && isHackerNewsFilterVisible ? true : nil
            )
            : Endpoint.rssFeedItems(
                feedType: rssFeedItemFeedType,
                after: after,
                limit: 10,
                mediaType: mediaType,
                hasHackerNewsReferences: hasHackerNewsReferences && isHackerNewsFilterVisible ? true : nil
            )
        let response: NativeRssFeedItemsResponse = try await client.send(endpoint)
        let rows = response.results.compactMap { result -> NativeForwardRow? in
            guard let item = response.rssFeedItems[result.entityId ?? result.id] else { return nil }
            let title = item.title ?? item.data?.title ?? item.rssFeed?.title
                ?? URL(string: item.url?.url ?? "")?.host
            var resultRow = forwardRow(
                id: result.id,
                icon: itemIcon(for: item.mediaType),
                title: title.map(rawText) ?? appText(.nativeSwiftRouteSurfaceRssItem),
                detail: hackerNewsDetail(
                    item.rssFeed?.title.map(rawText) ?? listItemMediaTypeText(item.mediaType),
                    references: response.rssFeedItemHackerNewsReferences?[item.id]
                )
            )
            resultRow.row.impressionItemId = item.id
            return resultRow
        }
        return NativeForwardPage(rows: rows, pageInfo: response.pageInfo)
    }
}
