import VouchaModels

struct PostsPage: Decodable {
    struct ResultItem: Decodable {
        let id: String?
        let entityId: String?
        let deliveryType: String?
        let note: String?
        let sharedById: String?
    }

    struct PageInfo: Decodable {
        let hasNextPage: Bool
        let endCursor: String?
    }

    let results: [ResultItem]
    let pageInfo: PageInfo
    let posts: [String: Post]
    let users: [String: PublicUser]?
    let postsMetrics: [String: PostMetrics]
    let postElections: [String: PostElection]
    let markdownToHtml: [String: String]?
    let electionVotes: [String: PostVote]?
    let bookmarks: [String: [String: Bool]]?
    let postHackerNewsReferences: [String: HackerNewsReferences]?
    let postLinkEmbeds: [String: UrlEmbed]?

    struct PostVote: Decodable {
        let choice: ElectionVoteChoice
    }
}
