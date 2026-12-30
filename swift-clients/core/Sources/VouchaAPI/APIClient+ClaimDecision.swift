import Foundation
#if canImport(FoundationNetworking)
    import FoundationNetworking
#endif

public struct ClaimDecisionRateLimit: Error {
    public let retryAt: Date?
}

public extension APIClient {
    /// The claimant's notification sheet needs the server's wait without changing other claim lists.
    func claimDecisionPage<T: Decodable>(topicId: String, after: String?) async throws -> T {
        let endpoint = Endpoint.topicClaims(idOrSlug: topicId, mineOnly: true, after: after)
        try await ensureSessionBootstrap()
        let (data, response) = try await executeBuffered(endpoint)
        if let http = response as? HTTPURLResponse, http.statusCode == 429 {
            let seconds = http.value(forHTTPHeaderField: "Retry-After").flatMap(UInt32.init)
            let retryAt = seconds.flatMap { $0 > 0 ? now().addingTimeInterval(TimeInterval($0)) : nil }
            throw ClaimDecisionRateLimit(retryAt: retryAt)
        }
        return try decodeResponse(data, response: response, endpointPath: endpoint.path)
    }
}
