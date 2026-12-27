import Foundation
import VouchaModels

public enum NativeBrowseKind: Sendable {
    case topics
    case hostnames
    case urls

    fileprivate func endpoint(limit: Int) -> Endpoint {
        switch self {
        case .topics: .topics(limit: limit)
        case .hostnames: .hostnames(limit: limit)
        case .urls: .urls(limit: limit)
        }
    }
}

public enum NativePostTopicFilter: Sendable {
    case topics(String)
    case reviewTopic(String)
    case experienceTopic(String)

    fileprivate var queryItem: URLQueryItem {
        switch self {
        case let .topics(id): .init(name: "topics", value: id)
        case let .reviewTopic(id): .init(name: "review_topic", value: id)
        case let .experienceTopic(id): .init(name: "experience_topic", value: id)
        }
    }
}

public struct NativePostBrowseQuery: Sendable {
    let search: String?
    let sort: String
    let timeRange: String
    let topic: NativePostTopicFilter?
    let hasHackerNewsReferences: Bool
    let postTypes: String?
    let experienceTemplateKey: String?
    let experienceResult: String?
    let experienceCreditScoreRange: String?
    let limit: Int

    public init(
        sort: String, timeRange: String, topic: NativePostTopicFilter?,
        hasHackerNewsReferences: Bool, postTypes: String?,
        experienceTemplateKey: String? = nil, experienceResult: String? = nil,
        experienceCreditScoreRange: String? = nil, search: String? = nil, limit: Int = 10
    ) {
        self.search = search
        self.sort = sort
        self.timeRange = timeRange
        self.topic = topic
        self.hasHackerNewsReferences = hasHackerNewsReferences
        self.postTypes = postTypes
        self.experienceTemplateKey = experienceTemplateKey
        self.experienceResult = experienceResult
        self.experienceCreditScoreRange = experienceCreditScoreRange
        self.limit = limit
    }

    func queryItems(after: String?) -> [URLQueryItem] {
        var items: [URLQueryItem] = [
            .init(name: "limit", value: "\(limit)"), .init(name: "sort", value: sort),
            .init(name: "time_range", value: timeRange)
        ]
        if let search { items.append(.init(name: "q", value: search)) }
        if let topic { items.append(topic.queryItem) }
        if hasHackerNewsReferences { items.append(.init(name: "has_hacker_news_references", value: "true")) }
        if let postTypes { items.append(.init(name: "post_types", value: postTypes)) }
        if let experienceTemplateKey {
            items.append(.init(name: "experience_template_key", value: experienceTemplateKey))
        }
        if let experienceResult { items.append(.init(name: "experience_result", value: experienceResult)) }
        if let experienceCreditScoreRange {
            items.append(.init(name: "experience_credit_score_range", value: experienceCreditScoreRange))
        }
        if let after { items.append(.init(name: "after", value: after)) }
        return items
    }
}

public extension APIClient {
    func nativeBrowse<Response: Decodable>(kind: NativeBrowseKind, limit: Int) async throws -> Response {
        try await send(kind.endpoint(limit: limit))
    }

    func nativeTopicBootstrap<Response: Decodable>(limit: Int, sort: String) async throws -> Response {
        try await send(.topics(limit: limit, sort: sort))
    }

    func nativeCompareTopics<Response: Decodable>(slugs: [String]) async throws -> Response {
        try await send(Endpoint(.GET, path: "/api/v1/topics/compare", queryItems: [
            .init(name: "slugs", value: slugs.joined(separator: ","))
        ]))
    }

    func nativeCompareHostnames<Response: Decodable>(ids: [String]) async throws -> Response {
        try await send(Endpoint(.GET, path: "/api/v1/hostnames/compare", queryItems: [
            .init(name: "ids", value: ids.joined(separator: ","))
        ]))
    }

    func nativeCommunities<Response: Decodable>(limit: Int) async throws -> Response {
        try await send(.communities(limit: limit))
    }

    func nativeTrendingRssFeeds<Response: Decodable>(limit: Int) async throws -> Response {
        try await send(Endpoint(.GET, path: "/api/v1/rss-feeds", queryItems: [
            .init(name: "limit", value: "\(limit)"), .init(name: "sort", value: "trending")
        ]))
    }

    func nativeSearchUsers(query: String, after: String?, limit: Int) async throws -> Page<UserSearchResult> {
        var queryItems: [URLQueryItem] = [.init(name: "q", value: query), .init(name: "limit", value: "\(limit)")]
        if let after { queryItems.append(.init(name: "after", value: after)) }
        return try await send(Endpoint(.GET, path: "/api/v1/users", queryItems: queryItems))
    }

    func nativeBrowsePosts<Response: Decodable>(
        _ query: NativePostBrowseQuery, after: String?
    ) async throws -> Response {
        let items = query.queryItems(after: after)
        return try await send(Endpoint(.GET, path: "/api/v1/posts", queryItems: items))
    }
}
