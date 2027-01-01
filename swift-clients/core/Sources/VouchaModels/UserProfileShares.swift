import Foundation

public struct UserProfileShares: Decodable, Sendable {
    public let sharesVisibility: UserPrivacyAudience
    public let results: [UserProfileShare]
    public let pageInfo: Page<UserProfileShare>.PageInfo
}

public struct UserProfileShare: Decodable, Identifiable, Sendable {
    public enum EntityType: String, Decodable, Sendable {
        case post
        case rssFeedItem = "rss_feed_item"
    }

    public let id: String
    public let sharedAt: Date
    @RequiredNullable
    public var note: String?
    public let entityId: String
    public let entityType: EntityType
    public let title: String
    public let path: String
}
