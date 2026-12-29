import Foundation
#if !canImport(Darwin)
    import FoundationNetworking
#endif

public struct ProductEvent: Encodable, Sendable {
    public enum Page: String, Encodable, Sendable {
        case landingPage = "landing_page"
        case rssFeed = "rss_feed"
        case rssFeedItem = "rss_feed_item"
    }

    private let type: String
    private let pageKind: Page
    private let pageId: String
    private let targetKind: String?
    private let targetId: String?
    private let groupMemberId: String?

    public init?(page: Page, id: String) {
        guard UUID(uuidString: id) != nil else { return nil }
        type = "page_view"
        pageKind = page
        pageId = id
        targetKind = nil
        targetId = nil
        groupMemberId = nil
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
