import VouchaModels

struct CommunityForwardRow: Identifiable {
    let id: String
    let row: NativeRouteDestinationRow
    /// The state of a recent action whose feedback is a label only, such as a held or approved post.
    var labelOnlyState: CommunityAutomodActionCurrentState?
    var isLabelled = false
    /// The post and rule a moderation history entry names.
    var modlog: CommunityModlogDetails?
}

struct CommunityForwardPage {
    let items: [CommunityForwardRow]
    let endCursor: String?
    let hasMore: Bool
    /// Present only for post pages. An empty value means the accepted page has no post embeds.
    let postEmbedsByPostId: [String: UrlEmbed]?
    /// Present only for news pages. An empty value means the accepted page has no news embeds.
    let rssFeedItemEmbedsById: [String: UrlEmbed]?

    init(
        items: [CommunityForwardRow],
        endCursor: String?,
        hasMore: Bool,
        postEmbedsByPostId: [String: UrlEmbed]? = nil,
        rssFeedItemEmbedsById: [String: UrlEmbed]? = nil
    ) {
        self.items = items
        self.endCursor = endCursor
        self.hasMore = hasMore
        self.postEmbedsByPostId = postEmbedsByPostId
        self.rssFeedItemEmbedsById = rssFeedItemEmbedsById
    }

    static func terminal(_ rows: [NativeRouteDestinationRow]) -> Self {
        .init(
            items: rows.enumerated().map { index, row in
                .init(id: "terminal-\(index)-\(row.title)-\(row.detail)", row: row)
            },
            endCursor: nil,
            hasMore: false,
            postEmbedsByPostId: nil,
            rssFeedItemEmbedsById: nil
        )
    }
}
