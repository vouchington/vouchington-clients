import Foundation

public enum ExperienceTemplateKey: String, Codable, Hashable, Sendable, CaseIterable {
    case creditCard = "credit_card"
    case bankAccount = "bank_account"
    case airlineLoyalty = "airline_loyalty"
    case university
    case employer
    case citizenshipVisa = "citizenship_visa"
    case propertyManagement = "property_management"
}

public enum BroadcastScope: String, Codable, Sendable {
    case everyone, users, followers, mutualFollowers = "mutual_followers"
}

public enum PostPrivacy: String, Codable, Sendable {
    case `public`, `private`
}

public enum ClearanceStatus: String, Codable, Sendable {
    case pending, approved, rejected, inReview = "in_review"
}
