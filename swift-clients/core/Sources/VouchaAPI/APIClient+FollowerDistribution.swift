import Foundation
#if canImport(FoundationNetworking)
    import FoundationNetworking
#endif

public struct FollowerDistributionFailure: Error {
    public let statusCode: Int
    public let retryAt: Date?
    public let userMessage: String?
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
                    statusCode: 429, retryAt: http.retryDeadline(now: now), userMessage: nil
                )
            }
            // The general API message also includes diagnostics such as detail and title.
            // Only the dedicated user-facing field can be shown verbatim on a note refusal.
            if [400, 422].contains(http.statusCode),
               let message = APIErrorPayload.decode(from: data, logger: logger)?.userErrorText?
               .trimmingCharacters(in: .whitespacesAndNewlines), !message.isEmpty {
                throw FollowerDistributionFailure(statusCode: http.statusCode, retryAt: nil, userMessage: message)
            }
        }
        return try decodeResponse(data, response: response, endpointPath: endpoint.path)
    }
}
