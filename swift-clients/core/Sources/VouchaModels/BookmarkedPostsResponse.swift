/// Bookmark collections return posts directly alongside optional per-post metadata.
public struct BookmarkedPostsResponse<Item: Decodable & Sendable>: Decodable, Sendable {
    public let results: [Item]
    public let pageInfo: Page<Item>.PageInfo?
    public let postLinkEmbeds: [String: UrlEmbed]?
    public let postHackerNewsReferences: [String: HackerNewsReferences]?
}

extension BookmarkedPostsResponse: Encodable where Item: Encodable {}
