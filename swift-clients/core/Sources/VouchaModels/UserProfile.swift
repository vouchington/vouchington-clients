import Foundation

public struct UserProfileResponse: Codable, Sendable {
    public var isSearchIndexable: Bool?
    public let user: PublicUser
    public let blueskyAccount: BlueskyAccount?
    public let userBioHtml: String?
    public let userMetrics: UserProfileMetrics?
    public let profileLinks: [ProfileLink]
    public let userVouchElection: UserTrustElection?
}

public struct UserTrustElection: Codable, Sendable {
    public let votesCountUp: Int
    public let votesCountDown: Int
    public let votesScoreNet: Double
}

public struct UserTrustContext: Codable, Sendable {
    public let positiveByFollowing: UserTrustContextGroup
    public let negativeByFollowing: UserTrustContextGroup
    public let electionVote: ElectionVote?
}

public struct UserTrustContextGroup: Codable, Sendable {
    public let total: Int
    public let users: [PublicUser]

    package func refreshingUsers(from page: [PublicUser]) -> Self {
        Self(total: total, users: users.map { voter in
            page.last { $0.id == voter.id } ?? voter
        })
    }
}

public struct UserProfileMetrics: Codable, Sendable {
    public var countsAreMinimum: Bool?
    public let id: String
    public let listsVisible: [String: Bool]?
    public let count: [String: Int]
    public let viewerCount: [String: Int]?
    public let countCapped: [String: Bool]?
    public let privateCount: [String: Int]?
    public let privateCountCapped: [String: Bool]?

    public func visibleCount(_ key: String) -> Int {
        viewerCount?[key] ?? count[key] ?? 0
    }

    public func isVisibleCountCapped(_ key: String) -> Bool {
        viewerCount?[key] == nil && countCapped?[key] == true
    }
}

public struct UserProfilePostFeedResponse: Codable, Sendable {
    public let results: [UserProfilePostResult]
    public let pageInfo: Page<UserProfilePostResult>.PageInfo
    public let posts: [String: Post]
    public let postsMetrics: [String: PostMetrics]
    public let postElections: [String: PostElection]
    public let electionVotes: [String: PostVote]?
    public let markdownToHtml: [String: String]?
    public let postHackerNewsReferences: [String: HackerNewsReferences]?
}

public struct UserProfilePostResult: Codable, Identifiable, Sendable {
    public let id: String
    public let postType: PostType
}
