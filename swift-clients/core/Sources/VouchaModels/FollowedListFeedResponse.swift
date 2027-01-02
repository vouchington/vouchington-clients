import Foundation

public struct FollowedListEntry: Codable, Identifiable, Sendable {
    public let entityType: String
    public let id: String
    public let listId: String
    public let listName: String
    public let itemType: ListItemType
    public let entityId: String
    @RequiredNullable public var entityLabel: String?
    public let orderIndex: Int?
    public let createdAt: Date
    public let mediaType: String?
    public let path: String
    public let isRead: Bool

    private enum CodingKeys: String, CodingKey {
        case entityType = "__entityType"
        case id, listId, listName, itemType, entityId, entityLabel, orderIndex, createdAt, mediaType, path, isRead
    }
}

public struct FollowedListFeedResponse: Codable, Sendable {
    public let results: [ListReference]
    public let pageInfo: Page<ListReference>.PageInfo
    public let bookmarkBatchLimit: Int
    public let listItems: [String: FollowedListEntry]
    public let rssFeedItems: [String: RssFeedItem]
    public let posts: [String: Post]
    public let bookmarks: [String: [String: Bool]]?
    public let rssFeedBookmarks: [String: [String: Bool]]
    public let rssFeedItemEmbeds: [String: UrlEmbed]
    public let rssFeedItemElections: [String: RssFeedItemElection]
    public let rssFeedItemContentHtml: [String: String]
    public let rssFeedItemThumbnailUrl: [String: String]
    public let rssFeedItemHackerNewsReferences: [String: HackerNewsReferences]
    public let relatedPostsByUrlId: [String: [String]]
    public let postElections: [String: PostElection]
    public let postHackerNewsReferences: [String: HackerNewsReferences]
    public let postsMetrics: [String: PostMetrics]
    public let electionVotes: [String: PostVote]
    public let communities: [String: Community]
}
