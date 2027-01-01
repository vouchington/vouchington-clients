import Foundation
#if canImport(FoundationNetworking)
    import FoundationNetworking
#endif

public struct FollowerDistributionFailure: Error {
    public let statusCode: Int
    public let retryAt: Date?
    public let userMessage: String?
    public let noteRejected: Bool
}

public extension APIClient {
    func sendFollowerDistribution<T: Decodable>(_ endpoint: Endpoint, expectedSessionEpoch: UInt64) async throws -> T {
        try await ensureSessionBootstrap()
        let (data, response) = try await mutationData(
            for: buildRequest(endpoint), endpoint: endpoint, expectedEpoch: expectedSessionEpoch
        )
        if let http = response as? HTTPURLResponse {
            if http.statusCode == 429 {
                throw FollowerDistributionFailure(
                    statusCode: 429, retryAt: http.retryDeadline(now: now), userMessage: nil, noteRejected: false
                )
            }
            // The general API message also includes diagnostics such as detail and title.
            // Only the dedicated user-facing field can be shown verbatim on a note refusal.
            if endpoint.method == .POST, [400, 422].contains(http.statusCode),
               let payload = APIErrorPayload.decode(from: data, logger: logger) {
                let rejected = http.statusCode == 400 && payload.code == "MODERATION_VIOLATION"
                let message = payload.userErrorText?.trimmingCharacters(in: .whitespacesAndNewlines)
                if rejected || message?.isEmpty == false {
                    throw FollowerDistributionFailure(
                        statusCode: http.statusCode, retryAt: nil, userMessage: message, noteRejected: rejected
                    )
                }
            }
        }
        return try decodeResponse(data, response: response, endpointPath: endpoint.path)
    }
}
