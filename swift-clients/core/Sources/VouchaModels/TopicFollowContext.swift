/// `GET /api/v1/topics/:idOrSlug/follow-context`. Continuation pages carry empty vote groups.
public struct TopicFollowContextResponse: Codable, Sendable {
    public let positiveByFollowing: UserTrustContextGroup
    public let negativeByFollowing: UserTrustContextGroup
    public let followingTopicFollowers: TopicFollowerContext
}

/// People the viewer follows who follow the topic, newest viewer follow first.
public struct TopicFollowerContext: Codable, Sendable {
    /// A lower bound when `totalIsExact` is false. A continuation page counts only its own suffix.
    public let total: Int
    public let totalIsExact: Bool
    public let users: [PublicUser]
    /// Opaque. Send it back unchanged as `after`.
    public let nextCursor: String?
}
