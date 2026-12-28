import Foundation
import VouchaModels

struct WebSearchResponse: Codable {
    let results: [WebSearchResult]
    let pageInfo: Page<WebSearchResult>.PageInfo
}

struct WebSearchResult: Codable, Identifiable {
    let url: WebSearchURL
    let snippet: String?
    let matchType: String

    var id: String {
        url.id
    }
}

struct WebSearchURL: Codable, Identifiable {
    let id: String
    let hostname: WebSearchHostname
    let canonicalUrlId: String?
    let url: String
    let pathname: String
    let searchParams: [String: String]
}

struct WebSearchHostname: Codable, Identifiable {
    let id: String
    let hostname: String
    let topicId: String?
}

struct RecommendedTopicResult: Codable, Identifiable {
    let id: String
    let score: Double
    let reason: String
}

struct RecommendedTopicsResponse: Codable {
    let results: [RecommendedTopicResult]
    let pageInfo: Page<RecommendedTopicResult>.PageInfo
}

struct CommunityMembership: Decodable, Identifiable {
    let id: String
    let communityId: String
    let userId: String
    let role: String
    let approvedById: String?
    let createdAt: Date
    let updatedAt: Date
    let removedAt: Date?
    let removedById: String?
}

struct ListItemResponse: Codable {
    let listItem: ListItem
}

struct ListsContainingResponse: Codable {
    let listIds: [String]
}

struct RssFeedCrawlsResponse: Codable {
    let results: [RssFeedCrawl]
    let pageInfo: Page<RssFeedCrawl>.PageInfo
}

struct RssFeedCrawlResponse: Codable {
    let crawl: RssFeedCrawl
}
