import Foundation

public enum RecommendedTopicsSort: String, Codable, Sendable {
    case score, best
}

public struct FediverseSearchResponse: Codable, Sendable {
    public let buckets: [FediverseSearchBucket]
}

public struct FediverseSearchBucket: Codable, Sendable {
    public let provider: String
    public let status: String
    public let items: [FediverseSearchResult]
    public let nextCursor: String?
    public let errorCode: String?
}

public struct FediverseSearchResult: Codable, Identifiable, Sendable {
    public let provider: String
    public let resultType: String
    public let sourceHostname: String?
    public let externalUrl: String
    public let title: String
    public let summary: String
    public let authorName: String?
    public let authorUrl: String?
    public let publishedAt: Date?
    public let thumbnailUrl: String?

    public var id: String {
        externalUrl
    }
}
