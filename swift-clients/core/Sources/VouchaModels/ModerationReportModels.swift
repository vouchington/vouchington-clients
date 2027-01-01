import Foundation

public struct AuthoredContentText: Codable, Sendable {
    public struct Preview: Codable, Sendable {
        public let text: String
        public let truncated: Bool
        @RequiredNullable
        public var declaredLanguage: String?
        @RequiredNullable
        public var linguaRsDetectedLanguage: String?
    }

    public var preview: Preview?
    public let kind: String
    public let text: String
    @RequiredNullable
    public var declaredLanguage: String?
    @RequiredNullable
    public var linguaRsDetectedLanguage: String?
}

public enum ModerationReportStatus: String, Codable, CaseIterable, Sendable {
    case pending, reviewed, actioned, dismissed
}

public enum ModerationReportSort: String, Codable, CaseIterable, Sendable {
    case severity
    case mostReported = "most_reported"
    case createdAtAsc = "created_at_asc"
    case createdAtDesc = "created_at_desc"
}

public enum ModerationReportResolution: String, Codable, Sendable {
    case reviewed, dismissed
}

public struct ModerationReportJudgement: Codable, Sendable {
    public let id: String
    public let recommendedAction: String
    public let publicResponse: String
    public let internalResponse: String
    public let isStale: Bool
    public let judgedReportCount: Int?
    public let currentReportCount: Int
    public let judgedReportCountCapped: Bool
    public let currentReportCountCapped: Bool
}

public struct StaffModerationReport: Codable, Identifiable, Sendable {
    public let automaticJudgementEnabled: Bool
    public let id: String
    public let caseId: String
    public let createdAt: Date
    public let reviewedAt: Date?
    public let entityType: String
    public let entityId: String
    public let adminActionPath: String?
    public let targetLabel: String
    public let targetPath: String?
    public let targetUserId: String?
    public var removedFromCommunity: Bool?
    public let targetAvailable: Bool?
    @RequiredNullable
    public var targetContent: AuthoredContentText?
    public let targetIsRestricted: Bool
    public let reason: String
    public let status: ModerationReportStatus
    public let reportCount: Int
    public let reportCountCapped: Bool?
    public let reporterUserId: String
    public let reporterUsername: String?
    public let reporterIsDeleted: Bool
    @RequiredNullable
    public var reporterDisplayName: String?
    @RequiredNullable
    public var resolverUsername: String?
    @RequiredNullable
    public var resolverIsDeleted: Bool?
    @RequiredNullable
    public var resolverDisplayName: String?
    public let note: String?
    public let reportedNote: String?
    public let resolvedById: String?
    public let isSystemGenerated: Bool
    public let communityBanEvasion: CommunityBanEvasionContext?
    public let judgement: ModerationReportJudgement?
    @RequiredNullable
    public var postModerationContext: DecodedJSONValue?
    public let cursorCreatedAt: Date?
    public let cursorReportCount: Int?
    public let cursorSeverityRank: Int?
}

public struct MemberModerationReport: Codable, Identifiable, Sendable {
    public let id: String
    public let caseId: String
    public let createdAt: Date
    public let reviewedAt: Date?
    public let entityType: String
    public let entityId: String
    public let targetLabel: String
    public let targetPath: String?
    public let targetAvailable: Bool?
    @RequiredNullable
    public var targetContent: AuthoredContentText?
    public let reason: String
    public let status: ModerationReportStatus
    public let reportCount: Int
    @RequiredNullable
    public var postModerationContext: DecodedJSONValue?
}

public struct StaffFlatModerationReportsResponse: Codable, Sendable {
    public let reports: [StaffModerationReport]
    public let pageInfo: Page<StaffModerationReport>.PageInfo

    enum CodingKeys: String, CodingKey {
        case reports = "results"
        case pageInfo
    }
}

public struct MemberFlatModerationReportsResponse: Codable, Sendable {
    public let reports: [MemberModerationReport]
    public let pageInfo: Page<MemberModerationReport>.PageInfo

    enum CodingKeys: String, CodingKey {
        case reports = "results"
        case pageInfo
    }
}
