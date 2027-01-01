import Foundation

public struct EmbeddedRssFeedSidecar: Codable, Sendable {
    public let entityType: String?
    public let id: String
    public let title: String?
    public let feedType: String?
    public let categories: [DecodedJSONValue]?
    public let hostname: RssFeedSource.SourceHostname?
    public let topic: RssFeedTopic?
    public let publisherType: TopicReference?
    @TolerantNullable public var podcastShow: RssFeedSource.PodcastShowInfo?
    public let provenance: PublicContentProvenance?
    public let staffProvenance: StaffContentProvenance?
    public let isEnabled: Bool?
    public let lastFetchedAt: Date?

    enum CodingKeys: String, CodingKey {
        case entityType = "__entityType"
        case id, title, categories, feedType, hostname, topic, publisherType, podcastShow
        case isEnabled, lastFetchedAt, provenance, staffProvenance
    }

    init(_ source: RssFeedSource) {
        entityType = source.entityType
        id = source.id
        title = source.title
        feedType = source.feedType
        categories = source.categories
        hostname = source.hostname
        topic = source.topic
        publisherType = source.publisherType
        podcastShow = source.podcastShow
        provenance = source.provenance
        staffProvenance = source.staffProvenance
        isEnabled = source.isEnabled
        lastFetchedAt = source.lastFetchedAt
    }
}

public struct RssFeedItem: Codable, Identifiable, Sendable {
    public let entityType: String?
    public let id: String
    public let rssFeedId: String
    public let title: String?
    public let url: RssFeedItemURL?
    public let publishedAt: Date?
    public let creator: String?
    public let categories: [RssFeedItemCategory]?
    public let data: RssFeedItemData?
    var embed: UrlEmbed?
    public internal(set) var rssFeed: EmbeddedRssFeedSidecar?
    public let mediaContent: MediaContent?
    public internal(set) var thumbnailURL: String?
    public let mediaType: String?
    public let videoPlatform: String?
    public let election: RssFeedItemElection?
    @TolerantNullable public var linguaRsDetectedLanguage: String?

    public typealias RssFeedItemCategory = RssFeedItemCategoryModel
    public typealias MediaContent = RssFeedItemMediaContent
    public typealias RssFeedItemData = RssFeedItemDataModel
    public typealias RssFeedItemURL = RssFeedItemURLModel

    public init(
        id: String,
        rssFeedId: String,
        title: String?,
        url: RssFeedItemURL? = nil,
        publishedAt: Date?,
        creator: String?,
        categories: [RssFeedItemCategory]?,
        data: RssFeedItemData? = nil,
        rssFeed: RssFeedSource? = nil,
        mediaContent: MediaContent?,
        thumbnailURL: String? = nil,
        mediaType: String? = nil,
        videoPlatform: String? = nil,
        election: RssFeedItemElection? = nil,
        entityType: String? = nil,
        linguaRsDetectedLanguage: String? = nil
    ) {
        self.entityType = entityType
        self.id = id
        self.rssFeedId = rssFeedId
        self.title = title
        self.url = url
        self.publishedAt = publishedAt
        self.creator = creator
        self.categories = categories
        self.data = data
        self.rssFeed = rssFeed.map(EmbeddedRssFeedSidecar.init)
        self.mediaContent = mediaContent
        self.thumbnailURL = thumbnailURL
        self.mediaType = mediaType
        self.videoPlatform = videoPlatform
        self.election = election
        self.linguaRsDetectedLanguage = linguaRsDetectedLanguage
    }

    enum CodingKeys: String, CodingKey {
        case entityType = "__entityType"
        case id
        case rssFeedId
        case title
        case url
        case publishedAt
        case creator
        case categories
        case data
        case rssFeed
        case mediaContent
        case thumbnailURL = "thumbnailUrl"
        case mediaType
        case videoPlatform
        case election
        case linguaRsDetectedLanguage
    }

}
