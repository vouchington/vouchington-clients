import Foundation
import VouchaModels

public enum NativeBookmarkEntity: String, Sendable {
    case topics, users, urls, domains, communities
    case rssFeedItems = "rss-feed-items"
    case rssFeeds = "rss-feeds"
}

public enum NativeBookmarkMedia: String, Sendable {
    case article, audio, video
}

public enum NativeBookmarkFilter: Sendable {
    case media(NativeBookmarkMedia)
    case feed(SourceFeedType)

    fileprivate var queryItem: URLQueryItem {
        switch self {
        case let .media(type): .init(name: "media_type", value: type.rawValue)
        case let .feed(type): .init(name: "feed_type", value: type.rawValue)
        }
    }
}

public enum NativeSavedEntity: String, Sendable {
    case posts, urls, communities
    case rssFeedItems = "rss-feed-items"
}

public enum NativeBookmarkRoute: Sendable {
    case posts(userId: String, listType: String)
    case collection(userId: String, entity: NativeBookmarkEntity, listType: String, filter: NativeBookmarkFilter?)
    case dismissedFriends(userId: String)
}

public enum NativeModerationCountRoute: Sendable {
    case reports, warnings, bans, removedPosts
}

public enum NativeAccountSummaryRoute: Sendable {
    case profileLinks, apiKeys, asidePreferences, consents, contributionStatus
}

public extension APIClient {
    func nativeBookmarkPage<T: Decodable>(_ route: NativeBookmarkRoute, after: String?) async throws -> T {
        let endpoint: Endpoint
        switch route {
        case let .posts(userId, listType):
            endpoint = .userPosts(userId: userId, listType: listType, after: after)
        case let .collection(userId, entity, listType, filter):
            var items = filter.map { [$0.queryItem] } ?? []
            if let after { items.append(.init(name: "after", value: after)) }
            endpoint = Endpoint(.GET, path: "/api/v1/users/\(userId)/\(entity.rawValue)/\(listType)", queryItems: items)
        case let .dismissedFriends(userId):
            let items = after.map { [URLQueryItem(name: "after", value: $0)] } ?? []
            endpoint = Endpoint(
                .GET,
                path: "/api/v1/users/\(userId)/users/dismissed-recommendations",
                queryItems: items
            )
        }
        return try await send(endpoint)
    }

    func nativeSavedSummary<T: Decodable>(userId: String, entity: NativeSavedEntity) async throws -> T {
        try await send(Endpoint(.GET, path: "/api/v1/users/\(userId)/\(entity.rawValue)/saved"))
    }

    func nativeAccountSummary<T: Decodable>(_ route: NativeAccountSummaryRoute) async throws -> T {
        let endpoint: Endpoint = switch route {
        case .profileLinks: .myProfileLinks
        case .apiKeys: Endpoint(.GET, path: "/api/v1/my/api-keys")
        case .asidePreferences: Endpoint(.GET, path: "/api/v1/my/aside-preferences")
        case .consents: Endpoint(.GET, path: "/api/v1/my/consents")
        case .contributionStatus: .contributionStatus()
        }
        return try await send(endpoint)
    }

    func nativeModerationCount<T: Decodable>(_ route: NativeModerationCountRoute) async throws -> T {
        let endpoint: Endpoint = switch route {
        case .reports: .reports()
        case .warnings: .memberWarningNotices()
        case .bans: .memberCommunityBanNotices()
        case .removedPosts:
            Endpoint(.GET, path: "/api/v1/my/removed-posts", queryItems: [.init(name: "limit", value: "25")])
        }
        return try await send(endpoint)
    }

    func accountConfirmationPasskeys(after: String? = nil) async throws -> Page<AccountConfirmationPasskey> {
        var items = [URLQueryItem(name: "limit", value: "25")]
        if let after { items.append(.init(name: "after", value: after)) }
        return try await send(Endpoint(.GET, path: "/api/v1/auth/passkeys", queryItems: items))
    }

    static func validRssFeedImportStatusURL(_ value: String, importId: String, baseURL: URL) -> Bool {
        guard !importId.isEmpty, importId.allSatisfy({ $0.isASCII && ($0.isLetter || $0.isNumber || $0 == "-") }),
              let supplied = URLComponents(string: value),
              supplied.user == nil, supplied.password == nil,
              supplied.query == nil, supplied.fragment == nil,
              supplied.percentEncodedPath == Endpoint.rssFeedImportStatus(importId: importId).path
        else { return false }
        if supplied.scheme == nil {
            return supplied.host == nil && value.hasPrefix("/") && !value.hasPrefix("//")
        }
        guard let base = URLComponents(url: baseURL, resolvingAgainstBaseURL: false) else { return false }
        func effectivePort(_ value: URLComponents) -> Int? {
            value.port ?? (value.scheme?.lowercased() == "https" ? 443 : 80)
        }
        return supplied.scheme?.lowercased() == base.scheme?.lowercased()
            && supplied.host?.lowercased() == base.host?.lowercased()
            && effectivePort(supplied) == effectivePort(base)
    }
}
