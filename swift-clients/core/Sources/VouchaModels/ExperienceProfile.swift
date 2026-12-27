import Foundation

public struct ExperienceSubjectOption: Codable, Sendable {
    public let individualId: String
    @RequiredNullable
    public var name: String?
    public let awaitingFinancialAccess: Bool
}

public struct ExperienceProfileResponse: Codable, Sendable {
    @RequiredNullable
    public var financialProfile: ExperienceFinancialProfile?
}

public struct ExperienceFinancialProfile: Codable, Sendable {
    public let individualId: String
    public let currency: String
    public let updatedAt: Date
    @RequiredNullable
    public var creditScoreRange: String?
    @RequiredNullable
    public var statedIncomeRange: MoneyRange?
    @RequiredNullable
    public var totalCreditLimit: Money?
    @RequiredNullable
    public var yearsOfCreditHistory: Int?
    @RequiredNullable
    public var hardInquiries12m: Int?
    @RequiredNullable
    public var cardsOpened24m: Int?

    enum CodingKeys: String, CodingKey {
        case individualId, currency, updatedAt, creditScoreRange, statedIncomeRange, totalCreditLimit,
             yearsOfCreditHistory
        case hardInquiries12m = "hardInquiries12M"
        case cardsOpened24m = "cardsOpened24M"
    }
}

extension ExperienceFinancialProfile {
    /// Foundation's snake-case encoder cannot reconstruct the separator before a number.
    private enum CountKey: String, CodingKey {
        case inquiries = "hard_inquiries_12m"
        case opened = "cards_opened_24m"
    }

    public func encode(to encoder: any Encoder) throws {
        var container = encoder.container(keyedBy: CodingKeys.self)
        try container.encode(individualId, forKey: .individualId)
        try container.encode(currency, forKey: .currency)
        try container.encode(updatedAt, forKey: .updatedAt)
        try container.encode(creditScoreRange, forKey: .creditScoreRange)
        try container.encode(statedIncomeRange, forKey: .statedIncomeRange)
        try container.encode(totalCreditLimit, forKey: .totalCreditLimit)
        try container.encode(yearsOfCreditHistory, forKey: .yearsOfCreditHistory)
        var counts = encoder.container(keyedBy: CountKey.self)
        try counts.encode(hardInquiries12m, forKey: .inquiries)
        try counts.encode(cardsOpened24m, forKey: .opened)
    }
}
