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
