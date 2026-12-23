import Foundation
import VouchaAPI
import VouchaLocalization
import VouchaModels

extension NativeRouteSurfaceViewModel {
    func loadPostPage(client: APIClient, after: String?) async throws -> NativeForwardPage {
        let postTypes = topicPostType ?? postTypesFilter(for: destination ?? .feedPosts)
        let response: NativePostFeedResponse
        if destination == .postsBrowse || destination == .storiesBrowse || topicPostCollection != nil {
            let topic = try await topicPostFilter(client: client)
            let query = NativePostBrowseQuery(
                sort: topicPostSort, timeRange: postTimeRangeQueryValue, topic: topic,
                hasHackerNewsReferences: hasHackerNewsReferences && isHackerNewsFilterVisible, postTypes: postTypes
            )
            response = try await client.nativeBrowsePosts(query, after: after)
        } else {
            response = try await client.send(.posts(
                feedType: postFeedType, after: after, limit: 10, postTypes: postTypes,
                timeRange: PostTimeRange.lastWeek.rawValue
            ))
        }
        let rows = response.results.compactMap { result -> NativeForwardRow? in
            guard let post = response.posts[result.entityId ?? result.id] else { return nil }
            let subtitle = postFeedSubtitle(
                post: post, sharer: result.sharedById.flatMap { response.users?[$0] }
            )
            let title = NormalizedAuthoredText(
                text: post.title,
                declaredLanguage: post.declaredLanguage,
                detectedLanguage: post.linguaRsDetectedLanguage
            )
            return forwardRow(
                id: result.id,
                icon: postTypeIcon(for: post.postType),
                title: title?.text ?? post.slug.map(rawText) ?? postTypeText(post.postType),
                detail: hackerNewsDetail(subtitle, references: response.postHackerNewsReferences?[post.id]),
                declaredLanguage: title?.declaredLanguage,
                detectedLanguage: title?.detectedLanguage,
                provenance: post.provenance,
                staffProvenance: post.staffProvenance
            )
        }
        return NativeForwardPage(rows: rows, pageInfo: response.pageInfo)
    }

    /// Names the sharer, else the author, else no one, as the web's feed card does.
    private func postFeedSubtitle(post: NativePostSummary, sharer: PublicUser?) -> UiVerbatimText {
        if let name = AccountNamePresentation.name(sharer?.username) {
            return appText(.nativeSwiftRouteSurfaceSharedByUser, textParameters: ["user": name])
        }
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
                ?? URL(string: item.link ?? item.data?.link ?? item.rssFeed?.rssFeedUrl?.url ?? "")?.host
            return forwardRow(
                id: result.id,
                icon: itemIcon(for: item.mediaType),
                title: title.map(rawText) ?? appText(.nativeSwiftRouteSurfaceRssItem),
                detail: hackerNewsDetail(
                    item.rssFeed?.title.map(rawText) ?? listItemMediaTypeText(item.mediaType),
                    references: response.rssFeedItemHackerNewsReferences?[item.id]
                )
            )
        }
        return NativeForwardPage(rows: rows, pageInfo: response.pageInfo)
    }
}
