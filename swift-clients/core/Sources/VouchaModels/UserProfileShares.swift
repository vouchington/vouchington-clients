import Foundation

public struct UserProfileShares: Decodable, Sendable {
    public let sharesVisibility: UserPrivacyAudience
    public let results: [UserProfileShare]
    public let pageInfo: Page<UserProfileShare>.PageInfo
    public let hydration: ReadingCardEntities

    private enum CodingKeys: String, CodingKey {
        case sharesVisibility, results, pageInfo
    }

    public init(from decoder: any Decoder) throws {
        let fields = try decoder.container(keyedBy: CodingKeys.self)
        sharesVisibility = try fields.decode(UserPrivacyAudience.self, forKey: .sharesVisibility)
        results = try fields.decode([UserProfileShare].self, forKey: .results)
        pageInfo = try fields.decode(Page<UserProfileShare>.PageInfo.self, forKey: .pageInfo)
        hydration = try ReadingCardEntities(from: decoder)
    }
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
    public let source: Source?

    public struct Source: Decodable, Sendable {
        public let entityId: String
        public let entityType: EntityType
        public let title: String
        public let postType: PostType?
    }

    private enum CodingKeys: String, CodingKey {
        case id, sharedAt, note, unavailable, entityId, entityType, title, postType, path
    }

    public init(from decoder: any Decoder) throws {
        let fields = try decoder.container(keyedBy: CodingKeys.self)
        id = try fields.decode(String.self, forKey: .id)
        sharedAt = try fields.decode(Date.self, forKey: .sharedAt)
        _note = try fields.decode(RequiredNullable<String>.self, forKey: .note)
        if fields.contains(.unavailable) {
            guard try fields.decode(Bool.self, forKey: .unavailable),
                  !fields.contains(.entityId), !fields.contains(.entityType),
                  !fields.contains(.title), !fields.contains(.postType), !fields.contains(.path) else {
                throw DecodingError.dataCorruptedError(
                    forKey: .unavailable, in: fields, debugDescription: "Invalid unavailable share"
                )
            }
            source = nil
        } else {
            source = try Source(from: decoder)
        }
    }
}
