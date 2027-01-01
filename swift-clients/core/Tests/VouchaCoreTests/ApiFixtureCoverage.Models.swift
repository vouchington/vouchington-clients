import Foundation
import VouchaModels

public struct FixtureReference: Codable, Identifiable, Sendable {
    public let id: String
}

public struct ScoreVote: Codable, Sendable {
    public let entityType: String
    public let choice: ElectionVoteChoice
    public let createdAt: Date?
    public let entityId: String?
    public let userId: String?

    private enum CodingKeys: String, CodingKey {
        case entityType = "__entityType"
        case choice, createdAt, entityId, userId
    }
}

public struct HostnameTopUrl: Codable, Identifiable, Sendable {
    public let id: String
    public let pathname: String
    public let url: String
}

public struct ApiKeyCreationResponse: Codable, Sendable {
    public let apiKey: ApiKey
    public let rawKey: String
}

public struct ChatErrorResponse: Codable, Sendable {
    public let message: String
}

public struct CaptchaConfigResponse: Codable, Sendable {
    public let alwaysApprove: Bool
}

public struct NotificationResult: Codable, Identifiable, Sendable {
    public let entityType: String?
    public let id: String
    @RequiredNullable
    public var readAt: Date?

    private enum CodingKeys: String, CodingKey {
        case entityType = "__entityType"
        case id, readAt
    }
}

public struct NotificationsResponse: Codable, Sendable {
    public let notifications: [String: VouchaNotification]
    public let results: [NotificationResult]
    public let pageInfo: Page<NotificationResult>.PageInfo
    public let hydration: NotificationHydration

    private enum CodingKeys: String, CodingKey {
        case notifications, results, pageInfo
    }

    public init(from decoder: any Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        notifications = try container.decode([String: VouchaNotification].self, forKey: .notifications)
        results = try container.decode([NotificationResult].self, forKey: .results)
        pageInfo = try container.decode(Page<NotificationResult>.PageInfo.self, forKey: .pageInfo)
        hydration = try NotificationHydration(from: decoder)
    }

    public func encode(to encoder: any Encoder) throws {
        var container = encoder.container(keyedBy: CodingKeys.self)
        try container.encode(notifications, forKey: .notifications)
        try container.encode(results, forKey: .results)
        try container.encode(pageInfo, forKey: .pageInfo)
        try hydration.encode(to: encoder)
    }
}

public struct PostFeedResponse: Codable, Sendable {
    public let postHackerNewsReferences: [String: HackerNewsReferences]?
    public let results: [PostFeedResult]
    public let pageInfo: Page<PostFeedResult>.PageInfo
    public let posts: [String: Post]
    public let postsMetrics: [String: PostMetrics]?
    public let postElections: [String: PostElection]?
    public let electionVotes: [String: ScoreVote]?
    public let bookmarks: [String: [String: Bool]]?
    public let users: [String: PublicUser]?
    public let communities: [String: NotificationCommunity]?
}

public struct PostFeedResult: Codable, Identifiable, Sendable {
    public let entityId: String
    public let postType: PostType?
    public let deliveryType: String?
    public let sharedById: String?

    public let id: String
    public let entityType: String?

    private enum CodingKeys: String, CodingKey {
        case id, entityId, postType, deliveryType, sharedById
        case entityType = "__entityType"
    }
}

public struct HostnameResponse: Codable, Sendable {
    @RequiredNullable
    public var electionVote: ScoreVote?
    public let hostname: Hostname
    public let hostnameElection: RssFeedElectionSummary?
    public let rssFeeds: [RssFeedSource]
    public let topUrls: [Url]
    @RequiredNullable
    public var topic: Topic?
}

public struct HostnamesResponse: Codable, Sendable {
    public let results: [FixtureReference]
    public let pageInfo: Page<FixtureReference>.PageInfo
    public let hostnames: [String: Hostname]
    public let topics: [String: Topic]
    public let topUrlsByHostnameId: [String: [HostnameTopUrl]]
    public let electionVotes: [String: ScoreVote]
    public let hostnameElections: [String: RssFeedElectionSummary]
}

public struct UrlResponse: Codable, Sendable {
    public let canTriggerCrawl: Bool
    public let canViewCrawlHistory: Bool
    public let canViewLatestCrawl: Bool
    @RequiredNullable
    public var latestCrawl: UrlCrawl?
    public let rssFeedId: String?
    public let url: Url
    public let urlType: String?
}

public struct RssFeedItemFeedResponse: Codable, Sendable {
    let bookmarkBatchLimit: Int?
    public struct Item: Codable, Sendable {
        public let id: String
        public let entityType: String?
        public let entityId: String?
        @TolerantNullable public var storyId: String?
        public let publishedAt: Date?
        public let deliveryType: String?

        private enum CodingKeys: String, CodingKey {
            case id, entityId, storyId, publishedAt, deliveryType
            case entityType = "__entityType"
        }
    }

    public struct Expansion: Codable, Sendable {
        public let itemIds: [String]
    }

    public let posts: [String: Post]?
    public let postsMetrics: [String: PostMetrics]?
    public let stories: [String: Story]?
    public let storyExpansions: [String: Expansion]?
    public let users: [String: PublicUser]?
    public let relatedPostsByUrlId: [String: [String]]?
    public let rssFeedItemThumbnailUrl: [String: String]?
    public let results: [Item]
    public let pageInfo: Page<Item>.PageInfo
    public let rssFeedItems: [String: RssFeedItem]
    public let rssFeedItemElections: [String: RssFeedItemElection]?
    public let electionVotes: [String: ElectionVote]?
    public let storyMemberPages: [String: StoryMemberPage]?
    public let storyPostIds: [String: String]?
    public let rssFeedItemEmbeds: [String: UrlEmbed]?
    public let rssFeedBookmarks: [String: [String: Bool]]?
    public let rssFeedItemContentHtml: [String: String]?
    public let rssFeedItemHackerNewsReferences: [String: HackerNewsReferences]?
}

public struct Url: Codable, Identifiable, Sendable {
    public let entityType: String?
    public let id: String
    public let hostname: Hostname?
    @RequiredNullable
    public var canonicalUrlId: String?
    public let pathname: String
    public let searchParams: [String: String]?
    public let url: String

    private enum CodingKeys: String, CodingKey {
        case entityType = "__entityType"
        case id
        case hostname
        case canonicalUrlId
        case pathname
        case searchParams
        case url
    }
}
