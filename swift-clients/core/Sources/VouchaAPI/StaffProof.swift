import Foundation
#if canImport(FoundationNetworking)
    import FoundationNetworking
#endif

public struct StaffProofStatus: Decodable, Sendable {
    public let hasProof: Bool
    public let proofVerified: Bool
    public let proofRequestedUntil: Date?
    public let legalHold: Bool
    public let proofId: String?
    public let proofFacts: String?
    public let canVerify: Bool
}

public extension Endpoint {
    static func verifyProof(postId: String, proofId: String) -> Endpoint {
        Endpoint(
            .POST, path: authorProof(postId: postId).path + "/verify",
            body: ["proofId": proofId], bodyKeyEncodingStrategy: .useDefaultKeys
        )
    }
}

public extension APIClient {
    func downloadProof(postId: String, proofId: String, expectedEpoch: UInt64) async throws -> Data {
        try await ensureSessionBootstrap()
        let endpoint = Endpoint(.GET, path: Endpoint.authorProof(postId: postId).path + "/file")
        var request = try buildRequest(endpoint)
        request.cachePolicy = .reloadIgnoringLocalCacheData
        request.setValue("no-store", forHTTPHeaderField: "Cache-Control")
        let (data, response) = try await mutationData(for: request, endpoint: endpoint, expectedEpoch: expectedEpoch)
        guard let http = response as? HTTPURLResponse, http.statusCode == 200,
              http.mimeType == "application/octet-stream", http.value(forHTTPHeaderField: "X-Proof-Id") == proofId,
              !data.isEmpty, data.count <= AuthorProofFile.maximumBytes,
              http.expectedContentLength < 0 || http.expectedContentLength == data.count else {
            throw URLError(.badServerResponse)
        }
        return data
    }

    func verifyProof(postId: String, proofId: String, expectedEpoch: UInt64) async throws {
        try await ensureSessionBootstrap()
        let endpoint = Endpoint.verifyProof(postId: postId, proofId: proofId)
        let (_, response) = try await mutationData(
            for: buildRequest(endpoint), endpoint: endpoint, expectedEpoch: expectedEpoch
        )
        guard (response as? HTTPURLResponse)?.statusCode == 204 else { throw URLError(.badServerResponse) }
    }
}
