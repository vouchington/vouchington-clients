import Foundation

/// The server may add actions, so an unrecognized raw value must decode and stay readable.
public struct CommunityAutomodActionSetting: RawRepresentable, Codable, Hashable, Sendable {
    public let rawValue: String

    public init(rawValue: String) {
        self.rawValue = rawValue
    }

    public static let recordOnly = Self(rawValue: "record_only")
    /// Approves a post that waits for approval. It has no effect on a published post.
    public static let approve = Self(rawValue: "approve")
    public static let hold = Self(rawValue: "hold")
    public static let unpublish = Self(rawValue: "unpublish")

    /// The actions a person can choose. Nothing else is ever sent back to the server.
    public static let selectable: [Self] = [.recordOnly, .approve, .hold, .unpublish]

    public var isSelectable: Bool {
        Self.selectable.contains(self)
    }
}

public struct CommunityBan: Codable, Identifiable, Sendable {
    public let id: String
    public let caseId: String?
    public let communityId: String
    public let userId: String
    public let bannedById: String?
    public let reason: String?
    public let expiresAt: Date?
    public let createdAt: Date
    public let updatedAt: Date
    public let liftedAt: Date?
    public let liftedById: String?
}

public enum CommunityBanState: Sendable {
    case active
    case lifted
    case expired
}

public extension CommunityBan {
    /// Lifted wins over a passed expiry date; a ban that expires exactly now has expired.
    func state(at now: Date) -> CommunityBanState {
        if liftedAt != nil { return .lifted }
        if let expiresAt, expiresAt <= now { return .expired }
        return .active
    }
}

public struct CommunityBanEvasionContext: Codable, Sendable {
    public let communityId: String
    public let communitySlug: String
    public let sourceUserId: String
    @RequiredNullable
    public var sourceDisplayName: String?
    @RequiredNullable
    public var sourceUsername: String?
    @RequiredNullable
    public var sourceIsDeleted: Bool?
    public let score: Double
    public let flaggedAt: Date
}

public enum CommunityRestrictionOutcome: Sendable {
    case active
    case lifted
    case expired
}

public extension CommunityRestriction {
    /// A past restriction that nobody lifted ran out on its own.
    func outcome(in status: CommunityRestrictionStatus) -> CommunityRestrictionOutcome {
        if liftedAt != nil { return .lifted }
        return status == .past ? .expired : .active
    }
}

public struct CommunityRestriction: Codable, Identifiable, Sendable {
    public let id: String
    public let communityId: String
    public let restrictionType: CommunityRestrictionType
    public let activatedById: String?
    public let activatedAt: Date
    public let expiresAt: Date?
    public let createdAt: Date
    public let updatedAt: Date
    public let liftedAt: Date?
    public let liftedById: String?
    public let reason: String?
}
