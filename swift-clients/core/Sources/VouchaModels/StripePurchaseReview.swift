import Foundation

public struct StripePurchaseReview: Codable, Identifiable, Sendable, Equatable {
    public let id: String
    public let membershipSourceId: String
    public let membershipProviderLineageId: String
    public let membershipLineageBindingId: String
    public let originatingInvoiceId: String
    public let winningSourceKind: String
    public let winningPlan: String
    public let collisionAt: Date
    public let invoiceLineCount: Int
    public let mappedMembershipLineCount: Int
    public let createdAt: Date
}

public struct StripeReviewReceipt: Codable, Sendable {
    public let disposed: Bool
    public let reversalCaseCreated: Bool
}
