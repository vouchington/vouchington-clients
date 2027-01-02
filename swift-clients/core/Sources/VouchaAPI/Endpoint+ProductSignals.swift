import Foundation
#if !canImport(Darwin)
    import FoundationNetworking
#endif

public struct ProductEvent: Encodable, Sendable {
    public enum Page: String, Encodable, Sendable {
        case landingPage = "landing_page"
        case rssFeed = "rss_feed"
        case rssFeedItem = "rss_feed_item"
        case post, topic, user
    }

    private let type: String
    private let pageKind: Page?
    private let pageId: String?
    private let targetKind: String?
    private let targetId: String?
    private let groupMemberId: String?

    private var method: String?
    private var listKind: String?
    private var listId: String?
    private var itemKind: String?
    private var itemId: String?
    private var position: Int?

    private var searchKind: Feed?
    private var filterName: Filter?
    private var filterValue: String?

    public enum Feed: String, Encodable, Sendable {
        case communities
        case news, posts, videos, fediverse, command
        case topHashtags = "top-hashtags"
        case episodes = "podcast-episodes"
    }

    public enum Filter: String, Encodable, Sendable {
        case hackerNews = "hacker_news"
        case timeRange = "time_range"
        case feedType = "feed_type"
        case provider, mapping, tab, sort
    }

    public init?(impression list: ReadingList, itemId: String, position: Int) {
        guard position >= 0, UUID(uuidString: itemId) != nil else { return nil }
        if let id = list.id, UUID(uuidString: id) == nil { return nil }
        type = "impression"
        listKind = list.kind
        listId = list.id
        itemKind = list.itemKind
        self.itemId = itemId
        self.position = position
        pageKind = nil
        pageId = nil
        targetKind = nil
        targetId = nil
        groupMemberId = nil
    }

    public init?(feed: Feed, filter: Filter, value: String) {
        guard !value.isEmpty else { return nil }
        type = "filter"
        searchKind = feed
        filterName = filter
        filterValue = String(value.unicodeScalars.prefix(500))
        pageKind = nil
        pageId = nil
        targetKind = nil
        targetId = nil
        groupMemberId = nil
    }

    public enum Playback: String, Sendable {
        case rssFeedItem = "rss_feed_item"
        case post
    }

    public init?(openingRssItem id: String) {
        guard UUID(uuidString: id) != nil else { return nil }
        type = "open"
        pageKind = nil
        pageId = nil
        targetKind = Playback.rssFeedItem.rawValue
        targetId = id
        groupMemberId = nil
    }

    public init?(closingRssItemWithButton id: String) {
        guard UUID(uuidString: id) != nil else { return nil }
        type = "close"
        method = "button"
        pageKind = nil
        pageId = nil
        targetKind = Playback.rssFeedItem.rawValue
        targetId = id
        groupMemberId = nil
    }

    public init?(playing target: Playback, id: String) {
        guard UUID(uuidString: id) != nil else { return nil }
        type = "play"
        pageKind = nil
        pageId = nil
        targetKind = target.rawValue
        targetId = id
        groupMemberId = nil
    }

    public init?(page: Page, id: String) {
        guard UUID(uuidString: id) != nil else { return nil }
        type = "page_view"
        pageKind = page
        pageId = id
        targetKind = nil
        targetId = nil
        groupMemberId = nil
    }

    public enum ReaderClick: Sendable {
        case article(itemId: String)
        case source(postId: String, itemId: String)
        case hackerNews(page: Page, id: String, reference: Int)
    }

    public init?(click: ReaderClick) {
        type = "click"
        groupMemberId = nil
        switch click {
        case let .article(itemId):
            pageKind = .rssFeedItem
            pageId = itemId
            targetKind = "article_url"
            targetId = nil
        case let .source(postId, itemId):
            guard UUID(uuidString: itemId) != nil else { return nil }
            pageKind = .post
            pageId = postId
            targetKind = "rss_feed_item"
            targetId = itemId
        case let .hackerNews(page, id, reference):
            guard page == .rssFeedItem || page == .post, (1 ... 999_999_999_999_999).contains(reference) else {
                return nil
            }
            pageKind = page
            pageId = id
            targetKind = "hacker_news"
            targetId = String(reference)
        }
        guard let pageId, UUID(uuidString: pageId) != nil else { return nil }
    }

    public init?(landingPageId: String, itemId: String, groupMemberId: String? = nil) {
        guard UUID(uuidString: landingPageId) != nil, UUID(uuidString: itemId) != nil else { return nil }
        if let groupMemberId, UUID(uuidString: groupMemberId) == nil { return nil }
        type = "click"
        pageKind = .landingPage
        pageId = landingPageId
        targetKind = "item"
        targetId = itemId
        self.groupMemberId = groupMemberId
    }
}

public extension Endpoint {
    static func productEvents(_ events: [ProductEvent]) -> Endpoint {
        Endpoint(.POST, path: "/api/v1/events", body: ["events": events])
    }
}

public extension APIClient {
    nonisolated var globalPrivacyControlEnabled: Bool {
        session.configuration.httpAdditionalHeaders?.contains { key, value in
            guard let name = (key as? String)?.lowercased() else { return false }
            return (name == "sec-gpc" || name == "x-voucha-gpc") && value as? String == "1"
        } == true
    }
}
