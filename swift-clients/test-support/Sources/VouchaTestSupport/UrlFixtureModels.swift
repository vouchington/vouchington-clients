public struct UrlsFixture<Url: Codable & Sendable, PageInfo: Codable & Sendable>: Codable, Sendable {
    public let results: [Url]
    public let pageInfo: PageInfo
}

public struct UrlCrawlFixture<Crawl: Codable & Sendable>: Codable, Sendable {
    public let crawl: Crawl
    public let ogImageSideload: String?
}

public struct UrlCrawlsFixture<Crawl: Codable & Sendable, PageInfo: Codable & Sendable>: Codable, Sendable {
    public let results: [Crawl]
    public let pageInfo: PageInfo
}

public struct UrlCrawlTriggerResponse: Codable, Sendable {
    public let enqueuedCount: Int
    public let message: String
    public let rssFeedId: String?
    public let success: Bool
    public let target: String
}
