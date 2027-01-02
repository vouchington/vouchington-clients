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

public enum ReadingCard: Sendable {
    case hidden
    case article(RssFeedItem, RssFeedItemElection?, ElectionVoteChoice?, String?, String?)
    case post(Post, PostMetrics?, PostElection?, ElectionVoteChoice?)

    init?(id: String, type: ListItemType, page: ReadingCardEntities) {
        guard !id.isEmpty else { return nil }
        guard page.bookmarks?[id]?["hide"] != true else {
            self = .hidden
            return
        }
        let vote = page.electionVotes?[id]?.choice
        switch type {
        case .post:
            guard let post = page.posts?[id], post.id == id, post.deletedAt == nil else { return nil }
            self = .post(post, page.postsMetrics?[id], page.postElections?[id], vote)
        case .rssFeedItem:
            guard let item = page.rssFeedItems?[id], item.id == id else { return nil }
            self = .article(
                item.applyingEmbed(page.rssFeedItemEmbeds?[id]), page.rssFeedItemElections?[id], vote,
                page.rssFeedItemThumbnailUrl?[id], page.rssFeedItemContentHtml?[id]
            )
        }
    }
}
