import Foundation

/// Moderators receive only the community reference. Staff may also receive the source details.
public struct PendingReportBanEvasion: Codable, Sendable {
    public let communityId: String
    public let communitySlug: String
    public let sourceUserId: String?
    public let sourceDisplayName: String?
    public let sourceUsername: String?
    public let sourceIsDeleted: Bool?
    public let score: Double?
    public let flaggedAt: Date?
}

public struct CommunityPendingReport: Codable, Identifiable, Sendable {
    public let automaticJudgementEnabled: Bool?
    public let authorSeesRejectionReason: Bool
    public let targetPendingCommunityReview: Bool?
    public let targetAutomodHeld: Bool?
    public let targetReviewVersion: String?
    public let id: String
    public let caseId: String
    public let entityType: String
    public let entityId: String
    public let targetLabel: String
    public let targetPath: String?
    @RequiredNullable
    public var targetContent: AuthoredContentText?
    public let reason: String
    public let status: ModerationReportStatus
    public let reportCount: Int
    public let createdAt: Date
    @RequiredNullable
    public var reviewedAt: Date?
    public let targetUserId: String?
    public let reporterUserId: String?
    public let reporterUsername: String?
    public let reporterDisplayName: String?
    public let reporterIsDeleted: Bool?
    public let resolverDisplayName: String?
    public let resolverUsername: String?
    public let resolverIsDeleted: Bool?
    public let note: String?
    public let reportedNote: String?
    @RequiredNullable
    public var resolvedById: String?
    public let adminActionPath: String?
    public let targetAvailable: Bool?
    @RequiredNullable
    public var judgement: ModerationReportJudgement?
    @RequiredNullable
    public var communityBanEvasion: PendingReportBanEvasion?
    @RequiredNullable
    public var claim: CommunityModerationQueueClaim?
    @RequiredNullable
    public var escalatedAt: Date?
    @RequiredNullable
    public var escalatedById: String?

    public init(from decoder: any Decoder) throws {
        let data = try decoder.container(keyedBy: CodingKeys.self)
        // Community moderators receive redacted rows. Staff rows must include eligibility.
        if data.contains(.reporterUserId) || data.contains(.reporterUsername)
            || data.contains(.reporterDisplayName) || data.contains(.reporterIsDeleted) || data.contains(.note)
            || data.contains(.reportedNote) {
            automaticJudgementEnabled = try data.decode(Bool.self, forKey: .automaticJudgementEnabled)
        } else {
            automaticJudgementEnabled = try data.decodeIfPresent(Bool.self, forKey: .automaticJudgementEnabled)
        }
        authorSeesRejectionReason = try data.decode(Bool.self, forKey: .authorSeesRejectionReason)
        targetPendingCommunityReview = try data.decodeIfPresent(Bool.self, forKey: .targetPendingCommunityReview)
        targetAutomodHeld = try data.decodeIfPresent(Bool.self, forKey: .targetAutomodHeld)
        targetReviewVersion = try data.decodeIfPresent(String.self, forKey: .targetReviewVersion)
        id = try data.decode(String.self, forKey: .id)
        caseId = try data.decode(String.self, forKey: .caseId)
        entityType = try data.decode(String.self, forKey: .entityType)
        entityId = try data.decode(String.self, forKey: .entityId)
        targetLabel = try data.decode(String.self, forKey: .targetLabel)
        targetPath = try data.decodeIfPresent(String.self, forKey: .targetPath)
        _targetContent = try data.decode(RequiredNullable<AuthoredContentText>.self, forKey: .targetContent)
        reason = try data.decode(String.self, forKey: .reason)
        status = try data.decode(ModerationReportStatus.self, forKey: .status)
        reportCount = try data.decode(Int.self, forKey: .reportCount)
        createdAt = try data.decode(Date.self, forKey: .createdAt)
        _reviewedAt = try data.decode(RequiredNullable<Date>.self, forKey: .reviewedAt)
        targetUserId = try data.decodeIfPresent(String.self, forKey: .targetUserId)
        reporterUserId = try data.decodeIfPresent(String.self, forKey: .reporterUserId)
        reporterUsername = try data.decodeIfPresent(String.self, forKey: .reporterUsername)
        reporterDisplayName = try data.decodeIfPresent(String.self, forKey: .reporterDisplayName)
        reporterIsDeleted = try data.decodeIfPresent(Bool.self, forKey: .reporterIsDeleted)
        resolverDisplayName = try data.decodeIfPresent(String.self, forKey: .resolverDisplayName)
        resolverUsername = try data.decodeIfPresent(String.self, forKey: .resolverUsername)
        resolverIsDeleted = try data.decodeIfPresent(Bool.self, forKey: .resolverIsDeleted)
        reportedNote = try data.decodeIfPresent(String.self, forKey: .reportedNote)
        note = try data.decodeIfPresent(String.self, forKey: .note)
        _resolvedById = try data.decode(RequiredNullable<String>.self, forKey: .resolvedById)
        adminActionPath = try data.decodeIfPresent(String.self, forKey: .adminActionPath)
        targetAvailable = try data.decodeIfPresent(Bool.self, forKey: .targetAvailable)
        _judgement = try data.decode(RequiredNullable<ModerationReportJudgement>.self, forKey: .judgement)
        _communityBanEvasion = try data.decode(
            RequiredNullable<PendingReportBanEvasion>.self,
            forKey: .communityBanEvasion
        )
        _claim = try data.decode(RequiredNullable<CommunityModerationQueueClaim>.self, forKey: .claim)
        _escalatedAt = try data.decode(RequiredNullable<Date>.self, forKey: .escalatedAt)
        _escalatedById = try data.decode(RequiredNullable<String>.self, forKey: .escalatedById)
    }
}
