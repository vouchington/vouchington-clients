import Foundation
#if canImport(FoundationNetworking)
    import FoundationNetworking
#endif
import VouchaCore
import VouchaModels

/// Bound to the exact session that resolved the authenticated identity.
public struct MembershipAPITransport: MembershipPurchaseTransport {
    private let client: APIClient
    private let epoch: UInt64
    public let evidenceScope: String

    public init(client: APIClient, accountId: String, expectedEpoch: UInt64) async throws {
        struct Identity: Decodable { let id: String }
        struct Envelope: Decodable {
            let identity: Identity
        }
        let response = try await client.membershipRequest(.myIdentity, epoch: expectedEpoch)
        let user: Envelope = try await client.decodeResponse(response.data, response: response.http)
        guard !accountId.isEmpty, user.identity.id == accountId, client.sessionEpoch == expectedEpoch else {
            throw CancellationError()
        }
        self.client = client
        epoch = expectedEpoch
        evidenceScope = client.baseURL.absoluteString + "|" + accountId
    }

    public func checkSession() throws {
        try Task.checkCancellation()
        guard client.sessionEpoch == epoch else { throw CancellationError() }
    }

    public func createIntent(_ body: NativeMembershipIntentBody) async throws -> MembershipIntentSubmission {
        guard ["apple_app_store", "google_play", "microsoft_store"].contains(body.provider) else {
            throw MembershipPurchaseError.unexpectedResponse
        }
        let response = try await client.membershipRequest(.createMembershipPurchaseIntent(body), epoch: epoch)
        switch response.http.statusCode {
        case 409:
            let conflict: NativeMembershipPurchaseConflict = try await client.decodeResponse(
                response.data, response: response.http, allowingStatusCodes: [409]
            )
            guard conflict.code == "CONFLICT" else { throw MembershipPurchaseError.unexpectedResponse }
            return .conflict(conflict)
        case 201:
            return try await .created(client.decodeResponse(response.data, response: response.http))
        default: throw MembershipPurchaseError.unexpectedResponse
        }
    }

    public func submitVerification(
        _ body: NativeMembershipVerificationSubmission
    ) async throws -> MembershipVerificationSubmissionResult {
        guard ["apple_app_store", "google_play", "microsoft_store"].contains(body.provider) else {
            throw MembershipPurchaseError.unexpectedResponse
        }
        let response = try await client.membershipRequest(.createMembershipVerification(body), epoch: epoch)
        let accepted: NativeMembershipVerificationResponse = try await client.decodeResponse(
            response.data, response: response.http
        )
        switch response.http.statusCode {
        case 202: return .created(accepted)
        case 200: return .replayed(accepted)
        default: throw MembershipPurchaseError.unexpectedResponse
        }
    }

    public func verification(id: String) async throws -> NativeMembershipVerificationResponse {
        let response = try await client.membershipRequest(.membershipVerification(id: id), epoch: epoch)
        return try await client.decodeResponse(response.data, response: response.http)
    }

    public func membership() async throws -> NativeMembershipOverview {
        let response = try await client.membershipRequest(.membershipMe, epoch: epoch)
        return try await client.decodeResponse(response.data, response: response.http)
    }
}

private extension APIClient {
    func membershipRequest(_ endpoint: Endpoint, epoch: UInt64) async throws -> (data: Data, http: HTTPURLResponse) {
        guard sessionEpoch == epoch else { throw CancellationError() }
        try await ensureSessionBootstrap()
        try Task.checkCancellation()
        let (data, response) = try await mutationData(
            for: buildRequest(endpoint), endpoint: endpoint, expectedEpoch: epoch
        )
        guard sessionEpoch == epoch else { throw CancellationError() }
        guard let http = response as? HTTPURLResponse else { throw MembershipPurchaseError.unexpectedResponse }
        if (500 ... 599).contains(http.statusCode), let hint = http.value(forHTTPHeaderField: "Retry-After") {
            throw MembershipPurchaseError.retryLater(statusCode: http.statusCode, retryAfter: hint)
        }
        if http.statusCode != 409 { try validate(response: response, data: data) }
        return (data, http)
    }
}
