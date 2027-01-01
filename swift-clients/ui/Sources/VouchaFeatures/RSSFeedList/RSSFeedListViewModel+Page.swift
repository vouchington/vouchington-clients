import VouchaModels

struct RssFeedPage: Decodable {
    let rssFeedItemContentHtml: [String: String]?
    let bookmarkBatchLimit: Int?
    struct ResultItem: Decodable {
        let id: String
        let entityId: String?
        let storyId: String?
        let deliveryType: String?
        let sharedById: String?
        let note: String?
    }

    struct PageInfo: Decodable {
        let hasNextPage: Bool
        let endCursor: String?
    }

    let users: [String: PublicUser]?
    let results: [ResultItem]
    let pageInfo: PageInfo
    let rssFeedItems: [String: RssFeedItem]
    let rssFeedItemThumbnailUrl: [String: String]?
    let rssFeedItemHackerNewsReferences: [String: HackerNewsReferences]?
    let rssFeedItemEmbeds: [String: UrlEmbed]?
    let rssFeedItemElections: [String: RssFeedItemElection]?
    let electionVotes: [String: ElectionVote]?
    var bookmarks: [String: [String: Bool]]?
    struct Expansion: Decodable {
        let itemIds: [String]
    }

    let storyExpansions: [String: Expansion]?
    let storyMemberPages: [String: StoryMemberPage]?
    let storyPostIds: [String: String]?

    func preview(for storyId: String) -> (itemIds: [String], pageInfo: Page<RssFeedItem>.PageInfo)? {
        let members = storyMemberPages?[storyId]
        let expansion = storyExpansions?[storyId]
        guard members != nil || expansion != nil else { return nil }
        var seen = Set<String>()
        let ids = ((expansion?.itemIds ?? []) + (members?.itemIds ?? [])).filter { seen.insert($0).inserted }
        return (ids, members?.pageInfo ?? .init(hasNextPage: false))
    }
}
