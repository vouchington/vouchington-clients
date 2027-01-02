import VouchaAPI

extension NativeRouteSurfaceViewModel {
    var readingList: ProductEvent.ReadingList? {
        if topicPostCollection != nil {
            return topicDetailId.map(ProductEvent.ReadingList.topicPosts)
        }
        switch destination {
        case .topicsBrowse: return .topics
        case .sourcesBrowse: return .sources
        case .postsBrowse, .storiesBrowse: return .posts
        case .feedNews, .feedVideos, .feedPodcasts:
            return routeMatch?.path.hasPrefix("/feed/") == false ? .news : .feedNews
        case .userProfile:
            guard case .posts = userProfile.scope, let id = userProfile.header?.user.id else { return nil }
            return .profilePosts(id)
        default: return nil
        }
    }

    var readingQuery: [String?] {
        [
            currentUserId, routeMatch?.path, postTimeRangeQueryValue,
            String(hasHackerNewsReferences), sourceBrowseCategory
        ]
    }
}
