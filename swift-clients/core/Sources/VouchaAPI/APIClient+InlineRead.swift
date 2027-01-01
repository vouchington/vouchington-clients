import Foundation
#if canImport(FoundationNetworking)
    import FoundationNetworking
#endif

private struct ReadBatch: Encodable {
    let entityType = "rss_feed_item"
    let predicate = "read"
    let entityIds: [String]
}

private struct SavedReads: Decodable {
    let entityIds: [String]
}

public enum ReadBatchResult: Sendable {
    case saved([String])
    case smallerLimit(Int)
}

public extension APIClient {
    func markArticlesRead(_ ids: [String], viewer: String, epoch: UInt64) async throws -> ReadBatchResult {
        let endpoint = Endpoint(
            .PUT, path: "/api/v1/bookmarks/batch", headers: ["X-Expected-Viewer-Id": viewer],
            body: ReadBatch(entityIds: ids)
        )
        try await ensureSessionBootstrap()
        let (data, response) = try await mutationData(
            for: buildRequest(endpoint), endpoint: endpoint, expectedEpoch: epoch
        )
        if let http = response as? HTTPURLResponse, http.statusCode == 422,
           let limit = http.value(forHTTPHeaderField: "X-Bookmark-Batch-Limit").flatMap(Int.init),
           limit > 0, limit < ids.count {
            return .smallerLimit(limit)
        }
        let saved: SavedReads = try decodeResponse(data, response: response, endpointPath: endpoint.path)
        return .saved(saved.entityIds)
    }
}
