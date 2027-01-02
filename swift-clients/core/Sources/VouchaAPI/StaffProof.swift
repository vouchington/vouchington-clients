import Foundation
import VouchaModels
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

public struct StaffProofFacts: Hashable, Sendable {
    private let facts: Data

    public init(_ post: Post) throws {
        let encoder = JSONEncoder()
        encoder.keyEncodingStrategy = .convertToSnakeCase
        let data = try encoder.encode(post.structuredData)
        let ratings: [[String: Any]] = (post.reviewTopicRatings ?? []).sorted { $0.topicId < $1.topicId }
            .map { ["topic_id": $0.topicId, "rating": $0.rating] }
        var elements: [Any] = try [JSONSerialization.jsonObject(with: data, options: .fragmentsAllowed), ratings]
        if let key = post.experienceTemplateKey, !key.isEmpty { elements.append(key) }
        facts = try JSONSerialization.data(withJSONObject: elements, options: .sortedKeys)
    }

    public func matches(_ status: StaffProofStatus) -> Bool {
        guard let raw = status.proofFacts, let array = try? JSONSerialization.jsonObject(with: Data(raw.utf8)) as? [Any]
        else { return false }
        return (try? JSONSerialization.data(withJSONObject: array, options: .sortedKeys)) == facts
    }
}
