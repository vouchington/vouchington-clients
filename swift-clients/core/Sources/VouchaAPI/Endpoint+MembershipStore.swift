import Foundation
import VouchaModels

private struct EmptyJSONObjectBody: Encodable {}

public struct MembershipRefundBody: Encodable {
    public let cancel: Bool
    public let chargeId: String
    public let idempotencyKey: String
    public let invoiceId: String
    public let reason: String
    public let userId: String

    public init(
        cancel: Bool,
        chargeId: String,
        idempotencyKey: String,
        invoiceId: String,
        reason: String,
        userId: String
    ) {
        self.cancel = cancel
        self.chargeId = chargeId
        self.idempotencyKey = idempotencyKey
        self.invoiceId = invoiceId
        self.reason = reason
        self.userId = userId
    }
}

public extension Endpoint {
    static func createMembershipPurchaseIntent(_ body: NativeMembershipIntentBody) -> Endpoint {
        Endpoint(.POST, path: "/api/v1/membership-purchase-intents", body: body)
    }

    static func createMembershipVerification(_ body: NativeMembershipVerificationSubmission) -> Endpoint {
        Endpoint(.POST, path: "/api/v1/membership-verifications", body: body)
    }

    static func membershipVerification(id: String) -> Endpoint {
        Endpoint(.GET, path: "/api/v1/membership-verifications/\(pathSegment(id))")
    }

    static var microsoftStoreServiceTickets: Endpoint {
        Endpoint(
            .POST,
            path: "/api/v1/memberships/microsoft-store/service-tickets",
            body: EmptyJSONObjectBody()
        )
    }

    static func createMembershipRefund(_ body: MembershipRefundBody) -> Endpoint {
        Endpoint(.POST, path: "/api/v1/memberships/refunds", body: body)
    }
}
