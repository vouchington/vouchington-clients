import Foundation

public struct Household: Codable, Identifiable, Hashable, Sendable {
    public let id: String
    public let ownerId: String
    public let createdAt: Date?
    public let updatedAt: Date

    private enum CodingKeys: String, CodingKey {
        case id, createdAt, updatedAt
        case ownerId = "ownerUserId"
    }
}

public struct HouseholdMembership: Codable, Identifiable, Hashable, Sendable {
    public let id: String
    public let householdId: String
    public let individual: HouseholdIndividual
    public let relationship: String?
    public let updatedAt: Date
    /// `nil` when financial access does not apply to the membership.
    public let financialAccessGranted: Bool?

    public init(
        id: String,
        householdId: String,
        individual: HouseholdIndividual,
        relationship: String? = nil,
        updatedAt: Date,
        financialAccessGranted: Bool? = nil
    ) {
        self.id = id
        self.householdId = householdId
        self.individual = individual
        self.relationship = relationship
        self.updatedAt = updatedAt
        self.financialAccessGranted = financialAccessGranted
    }

    public func withFinancialAccess(_ granted: Bool) -> HouseholdMembership {
        HouseholdMembership(
            id: id,
            householdId: householdId,
            individual: individual,
            relationship: relationship,
            updatedAt: updatedAt,
            financialAccessGranted: granted
        )
    }
}

public struct HouseholdIndividual: Codable, Identifiable, Hashable, Sendable {
    public let id: String
    public let userId: String?
    public let username: String?
    public let updatedAt: Date
}

public struct HouseholdPage: Codable, Sendable {
    public let results: [Household]
    public let pageInfo: Page<Household>.PageInfo
    public let membershipPages: [String: HouseholdMembershipPage]?
}

public typealias HouseholdMembershipPage = Page<HouseholdMembership>

public struct HouseholdCreateResponse: Codable, Sendable {
    public let household: Household
}
