/// Top-level card data shared by list detail and profile shares.
public struct ReadingCardEntities: Codable, Sendable {
    public let bookmarkBatchLimit: Int?
    public let postLinkEmbeds: [String: UrlEmbed]?
    public let rssFeedItems: [String: RssFeedItem]?
    public let posts: [String: Post]?
    public let bookmarks: [String: [String: Bool]]?
    public let rssFeedBookmarks: [String: [String: Bool]]?
    public let rssFeedItemEmbeds: [String: UrlEmbed]?
    public let rssFeedItemElections: [String: RssFeedItemElection]?
    public let rssFeedItemContentHtml: [String: String]?
    public let rssFeedItemThumbnailUrl: [String: String]?
    public let rssFeedItemHackerNewsReferences: [String: HackerNewsReferences]?
    public let relatedPostsByUrlId: [String: [String]]?
    public let postElections: [String: PostElection]?
    public let postHackerNewsReferences: [String: HackerNewsReferences]?
    public let postsMetrics: [String: PostMetrics]?
    public let electionVotes: [String: PostVote]?
    public let communities: [String: Community]?
}
