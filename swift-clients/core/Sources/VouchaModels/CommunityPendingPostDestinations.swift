/// The part of a pending-posts page that says where each waiting link post points.
public struct CommunityPendingPostDestinationsResponse: Decodable, Sendable {
    public struct Post: Decodable, Sendable {
        public let reviewVersion: String?
    }

    public let posts: [String: Post]
    public let pageInfo: Page<CommunityModerationQueueEntry>.PageInfo
    public let postLinkEmbeds: [String: UrlEmbed]?
}
