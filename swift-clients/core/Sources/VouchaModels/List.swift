import Foundation

public enum ListVisibility: String, Codable, Sendable {
    case `private`
    case unlisted
    case `public`
}

public enum ListItemType: String, Codable, Sendable {
    case rssFeedItem = "rss_feed_item"
    case post
}

public struct UserList: Codable, Identifiable, Sendable {
    public let id: String
    public let entityType: String?
    public let ownerUserId: String
    public let name: String
    public let description: String?
    public let visibility: ListVisibility
    public let createdAt: Date
    public let updatedAt: Date
    public let removedAt: Date?
    public let provenance: PublicContentProvenance?
    public let staffProvenance: StaffContentProvenance?

    public func preservingCreationFacts(from existing: UserList) -> UserList {
        guard id == existing.id else { return self }
        return UserList(
            id: id, entityType: entityType, ownerUserId: ownerUserId,
            name: name, description: description, visibility: visibility,
            createdAt: createdAt, updatedAt: updatedAt, removedAt: removedAt,
            provenance: provenance ?? existing.provenance,
            staffProvenance: staffProvenance ?? existing.staffProvenance
        )
    }

    public func encode(to encoder: any Encoder) throws {
        var container = encoder.container(keyedBy: CodingKeys.self)
        try container.encode(id, forKey: .id)
        try container.encodeIfPresent(entityType, forKey: .entityType)
        try container.encode(ownerUserId, forKey: .ownerUserId)
        try container.encode(name, forKey: .name)
        try container.encodeIfPresent(description, forKey: .description)
        try container.encode(visibility, forKey: .visibility)
        try container.encode(createdAt, forKey: .createdAt)
        try container.encode(updatedAt, forKey: .updatedAt)
        try container.encode(removedAt, forKey: .removedAt)
        try container.encodeIfPresent(provenance, forKey: .provenance)
        try container.encodeIfPresent(staffProvenance, forKey: .staffProvenance)
    }

    private enum CodingKeys: String, CodingKey {
        case id, ownerUserId, name, description, visibility, createdAt, updatedAt, removedAt
        case provenance, staffProvenance
        case entityType = "__entityType"
    }
}

public struct ListItem: Codable, Identifiable, Sendable {
    public let id: String
    public let listId: String
    public let itemType: ListItemType
    public let entityId: String
    @RequiredNullable
    public var entityLabel: String?
    public let orderIndex: Int?
    public let createdAt: Date
    @TolerantNullable
    public var mediaType: String?
    public internal(set) var card: ReadingCard?
    public let isRead: Bool?
    public let entityType: String?

    private enum CodingKeys: String, CodingKey {
        case id, listId, itemType, entityId, entityLabel, orderIndex, createdAt, mediaType, isRead
        case entityType = "__entityType"
    }

    public func encode(to encoder: any Encoder) throws {
        var container = encoder.container(keyedBy: CodingKeys.self)
        try container.encode(id, forKey: .id)
        try container.encode(listId, forKey: .listId)
        try container.encode(itemType, forKey: .itemType)
        try container.encode(entityId, forKey: .entityId)
        try container.encode(entityLabel, forKey: .entityLabel)
        try container.encodeIfPresent(orderIndex, forKey: .orderIndex)
        try container.encode(createdAt, forKey: .createdAt)
        try container.encode(mediaType, forKey: .mediaType)
        try container.encodeIfPresent(isRead, forKey: .isRead)
        try container.encodeIfPresent(entityType, forKey: .entityType)
    }
}

public struct ListReference: Codable, Identifiable, Sendable {
    public let id: String
    public let entityType: String?

    private enum CodingKeys: String, CodingKey {
        case id
        case entityType = "__entityType"
    }
}

public typealias ListItemReference = ListReference

public struct ListsSearchResponse: Codable, Sendable {
    public let results: [ListReference]
    public let pageInfo: Page<ListReference>.PageInfo
    public let lists: [String: UserList]
}

public struct ListItemsResponse: Codable, Sendable {
    public let results: [ListItemReference]
    public let pageInfo: Page<ListItemReference>.PageInfo
    public let listItems: [String: ListItem]
    public let hydration: ReadingCardEntities

    private enum CodingKeys: String, CodingKey {
        case results, pageInfo, listItems
    }

    public init(from decoder: any Decoder) throws {
        let fields = try decoder.container(keyedBy: CodingKeys.self)
        results = try fields.decode([ListItemReference].self, forKey: .results)
        pageInfo = try fields.decode(Page<ListItemReference>.PageInfo.self, forKey: .pageInfo)
        let page = try ReadingCardEntities(from: decoder)
        hydration = page
        listItems = try fields.decode([String: ListItem].self, forKey: .listItems).mapValues { item in
            var row = item
            row.card = ReadingCard(id: item.entityId, type: item.itemType, page: page)
            return row
        }
    }

    public func encode(to encoder: any Encoder) throws {
        var fields = encoder.container(keyedBy: CodingKeys.self)
        try fields.encode(results, forKey: .results)
        try fields.encode(pageInfo, forKey: .pageInfo)
        try fields.encode(listItems, forKey: .listItems)
        try hydration.encode(to: encoder)
    }
}

public struct ListResponse: Codable, Sendable {
    public let list: UserList
}

public struct ImportCommunityListResponse: Codable, Sendable {
    public let posts: Int
    public let items: Int
}
