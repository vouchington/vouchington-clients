public struct BookmarkRssFeedItemsFixture<
    Item: Codable & Sendable, PageInfo: Codable & Sendable,
    Thumbnail: Codable & Sendable, Embed: Codable & Sendable
>: Codable, Sendable {
    public let results: [Item]
    public let pageInfo: PageInfo
    public let rssFeedItemThumbnailUrl: Thumbnail
    public let rssFeedItemEmbeds: [String: Embed]?
}

public struct BookmarkRssFeedsFixture<
    Feed: Codable & Sendable, PageInfo: Codable & Sendable, Election: Codable & Sendable
>: Codable, Sendable {
    public let results: [Feed]
    public let pageInfo: PageInfo
    public let topicElections: [String: Election]
    public let hostnameElections: [String: Election]
}
