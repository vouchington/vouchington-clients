public enum CommunityModerationQueueSource: String, Sendable {
    case report
    case communityReview = "community_review"
}

/// Why a post waiting for approval was held by automod.
public struct CommunityAutomodHold: Codable, Sendable {
    @RequiredNullable
    public var ruleId: String?
    /// What a person wrote for the rule. It is gone once the rule is hard-deleted.
    @RequiredNullable
    public var ruleText: String?
}
