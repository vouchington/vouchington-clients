import Foundation
#if !canImport(Darwin)
    import FoundationNetworking
#endif
import VouchaCore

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

public extension APIClient {
    func resolveMembershipRefund(
        operationID: String,
        reason: RefundResolution,
        expectedSessionEpoch: UInt64
    ) async throws {
        try await ensureSessionBootstrap()
        let endpoint = Endpoint.closeMembershipRefund(operationID: operationID, reason: reason)
        let (data, response) = try await mutationData(
            for: buildRequest(endpoint), endpoint: endpoint, expectedEpoch: expectedSessionEpoch
        )
        try validate(response: response, data: data, endpointPath: endpoint.path)
        let status = (response as? HTTPURLResponse)?.statusCode ?? 0
        guard status == 204 else { throw VouchaError.api(statusCode: status, preconditionCode: nil) }
    }
}
