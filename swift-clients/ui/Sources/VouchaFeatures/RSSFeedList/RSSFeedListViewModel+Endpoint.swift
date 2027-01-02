import VouchaAPI

extension RSSFeedListViewModel {
    func feedEndpoint(after cursor: String?) -> Endpoint {
        switch feedSource {
        case .your:
            Endpoint.rssFeedItems(
                feedType: contentType == .news ? newsScope.rawValue : contentType.feedType,
                after: cursor,
                limit: readerPages.pageSize(inline: inlineMode && contentType == .news),
                mediaType: contentType.mediaType,
                hasHackerNewsReferences: hasHackerNewsReferences && isHackerNewsFilterVisible ? true : nil,
                unreadOnly: unreadOnly
            )
        case .all:
            Endpoint.allRssFeedItems(
                after: cursor,
                limit: readerPages.pageSize(inline: inlineMode && contentType == .news),
                mediaType: contentType.mediaType,
                hasHackerNewsReferences: hasHackerNewsReferences && isHackerNewsFilterVisible ? true : nil,
                unreadOnly: unreadOnly
            )
        }
    }

}
