/// Why the author's community post is not published yet. Only the author receives it. Any value,
/// including one this build does not know, means the post is unpublished, as on the web.
public struct CommunityReviewState: RawRepresentable, Codable, Sendable, Equatable {
    public static let pendingApproval = CommunityReviewState(rawValue: "pending_approval")
    public static let automodHeld = CommunityReviewState(rawValue: "automod_held")

    public let rawValue: String

    public init(rawValue: String) {
        self.rawValue = rawValue
    }
}
