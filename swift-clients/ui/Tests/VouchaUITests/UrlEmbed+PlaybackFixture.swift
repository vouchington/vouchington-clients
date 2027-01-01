import Foundation
@testable import VouchaModels

extension UrlEmbed {
    static func playbackFixture(
        id: String,
        mediaType: String,
        mediaURL: String?,
        seconds: Decimal? = nil,
        videoID: String? = nil
    ) -> Self {
        .init(
            mp4Url: nil, rssFeedItemId: id, sourceUrl: nil, title: nil, description: nil,
            providerName: nil, markdown: nil, thumbnailUrl: nil, playerUrl: nil,
            playerWidth: nil, playerHeight: nil, mediaType: mediaType, videoId: videoID,
            videoPlatform: videoID == nil ? nil : "youtube", enclosureUrl: mediaURL,
            enclosureType: mediaType == "audio" ? "audio/mpeg" : "video/mp4",
            durationSeconds: seconds, showId: nil, showTitle: nil, showTopicSlug: nil,
            showTopicType: nil, embedMetadata: nil, metaTags: nil,
            embedOembedUrl: nil, embedOembedResolvedAt: nil
        )
    }
}

extension RssFeedItemURLModel {
    init(url: String) {
        self.init(entityType: nil, id: nil, url: url, pathname: nil, searchParams: nil)
    }
}

extension EmbeddedRssFeedSidecar {
    static func playbackFixture(title: String, feedType: String) -> Self {
        .init(
            entityType: nil, id: "feed-1", title: title, feedType: feedType, categories: nil,
            hostname: nil, topic: nil, publisherType: nil, podcastShow: nil,
            provenance: nil, staffProvenance: nil, isEnabled: nil, lastFetchedAt: nil
        )
    }
}
