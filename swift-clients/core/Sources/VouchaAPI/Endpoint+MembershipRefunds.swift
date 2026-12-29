import Foundation

public enum RefundResolution: String, Codable, CaseIterable, Sendable {
    case outside = "refunded_outside_app"
    case dispute = "lost_dispute"
    case other = "paid_by_other_means"
}

public extension Endpoint {
    static func refundableCharges(userID: String) -> Endpoint {
        Endpoint(
            .GET, path: "/api/v1/memberships/refundable-charges",
            queryItems: [URLQueryItem(name: "user_id", value: userID)]
        )
    }

    static func closeMembershipRefund(operationID: String, reason: RefundResolution) -> Endpoint {
        Endpoint(
            .POST, path: "/api/v1/memberships/refund-operations/\(pathSegment(operationID))/resolution",
            body: ["reason": reason.rawValue]
        )
    }
}
