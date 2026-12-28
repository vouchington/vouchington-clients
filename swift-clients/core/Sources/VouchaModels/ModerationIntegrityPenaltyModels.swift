import Foundation

public enum IntegrityPenaltyStatus: String, Codable, CaseIterable, Sendable {
    case active, revoked
}

public struct ReportIntegrityPenalty: Codable, Identifiable, Sendable {
    public let id: String
    public let userId: String
    public let userIsDeleted: Bool
    public let reason: String
    @RequiredNullable
    public var sourceFlagType: String?
    @TolerantNullable
    public var reviewDueAt: Date?
    @TolerantNullable
    public var reviewedAt: Date?
    @TolerantNullable
    public var reviewedById: String?
    @RequiredNullable
    public var userDisplayName: String?
    @RequiredNullable
    public var userUsername: String?
    @RequiredNullable
    public var creatorDisplayName: String?
    @RequiredNullable
    public var creatorUsername: String?
    @RequiredNullable
    public var creatorIsDeleted: Bool?
    @RequiredNullable
    public var revokerDisplayName: String?
    @RequiredNullable
    public var revokerUsername: String?
    @RequiredNullable
    public var revokerIsDeleted: Bool?
    public let sourceFlagId: String?
    @RequiredNullable
    public var createdById: String?
    @TolerantNullable
    public var revokedAt: Date?
    @TolerantNullable
    public var revokedById: String?
    public let createdAt: Date
    public let updatedAt: Date
}

public struct ReportIntegrityPenaltiesResponse: Codable, Sendable {
    public let results: [ReportIntegrityPenalty]
    public let pageInfo: Page<ReportIntegrityPenalty>.PageInfo
}

public struct ReportIntegrityPenaltyEnvelope: Codable, Sendable {
    public let penalty: ReportIntegrityPenalty
}

public struct ReportIntegrityPenaltyRevokeResponse: Codable, Sendable {
    public let penalty: ReportIntegrityPenalty
    public let penaltyId: String
    public let userId: String
}
