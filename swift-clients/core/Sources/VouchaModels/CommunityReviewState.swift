/// Why the author or a community moderator can see a post that is hidden from the community.
public struct CommunityReviewState: RawRepresentable, Codable, Sendable, Equatable {
    public static let automodHeld = CommunityReviewState(rawValue: "automod_held")
    public static let communityRejected = CommunityReviewState(rawValue: "community_rejected")
    public static let communityRemoved = CommunityReviewState(rawValue: "community_removed")

    public var isReadOnly: Bool {
        self == .communityRejected || self == .communityRemoved
    }

    public let rawValue: String

    public init(rawValue: String) {
        self.rawValue = rawValue
    }
}
