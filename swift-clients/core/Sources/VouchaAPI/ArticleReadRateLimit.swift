import Foundation
#if canImport(FoundationNetworking)
    import FoundationNetworking
#endif

public struct ArticleReadRateLimit: Error {
    public let retryAt: Date?

    static func check(_ response: HTTPURLResponse, path: String?, now: () -> Date) throws {
        guard response.statusCode == 429, let path,
              path.hasPrefix("/api/v1/bookmarks/rss_feed_item/"), path.hasSuffix("/read") else { return }
        throw Self(retryAt: response.retryDeadline(now: now))
    }
}
