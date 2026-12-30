import Foundation

extension RssFeedItem {
    public init(from decoder: any Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        let data = try container.decodeIfPresent(RssFeedItemData.self, forKey: .data)
        let mediaContent = try container.decodeIfPresent(MediaContent.self, forKey: .mediaContent)
        let rssFeedSidecar = try container.decodeIfPresent(EmbeddedRssFeedSidecar.self, forKey: .rssFeed)
        guard let rssFeedId = try container.decodeIfPresent(String.self, forKey: .rssFeedId)
            ?? rssFeedSidecar?.id
        else {
            throw DecodingError.keyNotFound(
                CodingKeys.rssFeedId,
                .init(codingPath: container.codingPath, debugDescription: "Missing rss_feed_id and rss_feed.id")
            )
        }

        let decodedVideoID = try container.decodeIfPresent(String.self, forKey: .videoID) ?? data?.videoID
        let decodedVideoPlatform = try container.decodeIfPresent(String.self, forKey: .videoPlatform)
            ?? data?.videoPlatform
        try self.init(
            id: container.decode(String.self, forKey: .id),
            rssFeedId: rssFeedId,
            title: container.decodeIfPresent(String.self, forKey: .title) ?? data?.title,
            link: container.decodeIfPresent(String.self, forKey: .link) ?? data?.link,
            url: container.decodeIfPresent(RssFeedItemURL.self, forKey: .url),
            publishedAt: container.decodeIfPresent(Date.self, forKey: .publishedAt),
            creator: container.decodeIfPresent(String.self, forKey: .creator),
            categories: container.decodeIfPresent([RssFeedItemCategory].self, forKey: .categories),
            data: data,
            rssFeed: rssFeedSidecar?.resolvedSource,
            mediaContent: mediaContent,
            thumbnailURL: container.decodeIfPresent(String.self, forKey: .thumbnailURL) ?? data?.thumbnailURL,
            mediaType: container.decodeIfPresent(String.self, forKey: .mediaType)
                ?? data?.mediaType
                ?? mediaContent?.medium
                ?? mediaContent?.type,
            enclosureURL: container.decodeIfPresent(String.self, forKey: .enclosureURL)
                ?? data?.enclosureURL,
            enclosureType: container.decodeIfPresent(String.self, forKey: .enclosureType)
                ?? data?.enclosureType,
            durationSeconds: container.decodeIfPresent(Int.self, forKey: .durationSeconds)
                ?? data?.durationSeconds
                ?? mediaContent?.duration,
            videoID: Self.trimmedNonEmpty(decodedVideoID),
            videoPlatform: Self.trimmedNonEmpty(decodedVideoPlatform),
            election: container.decodeIfPresent(RssFeedItemElection.self, forKey: .election),
            entityType: container.decodeIfPresent(String.self, forKey: .entityType),
            rssFeedSources: container.decodeIfPresent([RssFeedSource].self, forKey: .rssFeedSources),
            guid: container.decodeIfPresent(String.self, forKey: .guid),
            linguaRsDetectedLanguage: container.decodeIfPresent(String.self, forKey: .linguaRsDetectedLanguage)
        )
    }

    private static func trimmedNonEmpty(_ value: String?) -> String? {
        guard let trimmed = value?.trimmingCharacters(in: .whitespacesAndNewlines), !trimmed.isEmpty else {
            return nil
        }
        return trimmed
    }
}
