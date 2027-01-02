/// Server-configured content caps from `GET /api/v1/content-limits`.
public struct ContentLimitsResponse: Codable, Sendable, Equatable {
    public var reader: ReaderLimits?
    public var followerDistributionNoteMax: Int?
    public var reviewExperienceLinksMaxItems: Int?
    public let postImagesMax: Int
    public let postMarkdownMaxLength: Int
    public let copyrightClaimantTargetsMax: Int
    public let followerDistributionRecipientsMax: Int
}

public struct ReaderLimits: Codable, Equatable, Sendable {
    public let emptyPageLimit: Int?
    public let compactPageSize: Int?
    public let inlinePageSize: Int?
    public let readBatchSize: Int?
    public let readDelayMs: Int?
    public let scrollWindowMs: Int?
    public let maxJumpPercent: Int?
}
