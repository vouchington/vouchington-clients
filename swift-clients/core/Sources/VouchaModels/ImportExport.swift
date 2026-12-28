import Foundation

public enum SourceFeedType: String, CaseIterable, Codable, Identifiable, Sendable {
    case article, podcast, video, mixed

    public var id: String {
        rawValue
    }
}

public enum SourceExportFormat: String, CaseIterable, Codable, Identifiable, Sendable {
    case csv, opml

    public var id: String {
        rawValue
    }
}

public enum SourceImportInput: Encodable, Sendable, Equatable {
    case urls([String])
    case csv(String)
    case opml(String)

    enum CodingKeys: String, CodingKey {
        case urls, csv, opml
        case follow = "shouldFollowImportedFeeds"
    }

    public func encode(to encoder: Encoder) throws {
        var container = encoder.container(keyedBy: CodingKeys.self)
        switch self {
        case let .urls(urls): try container.encode(urls, forKey: .urls)
        case let .csv(csv): try container.encode(csv, forKey: .csv)
        case let .opml(opml): try container.encode(opml, forKey: .opml)
        }
        try container.encode(true, forKey: .follow)
    }
}

public struct TopicImportBody: Codable, Sendable, Equatable {
    public let names: [String]
    public init(names: [String]) {
        self.names = names
    }
}

public enum ImportResultStatus: String, Codable, Sendable {
    case pending, followed, imported, sourceCreated = "source_created"
    case recommendationCreated = "recommendation_created"
    case alreadyFollowing = "already_following"
    case error, skipped
}

public enum RssFeedImportErrorCode: String, Codable, Sendable {
    case invalidURL = "INVALID_URL"
    case invalidFeedContent = "INVALID_FEED_CONTENT"
    case feedFetchTimeout = "FEED_FETCH_TIMEOUT"
    case contributionLimitExceeded = "CONTRIBUTION_LIMIT_EXCEEDED"
    case importFailed = "IMPORT_FAILED"
    case accountSuspended = "ACCOUNT_SUSPENDED"
    case relationLimitReached = "RELATION_LIMIT_REACHED"
}

public struct ImportResult: Codable, Identifiable, Sendable, Equatable {
    public let id: String?
    public let input: String
    public let status: ImportResultStatus
    public let error: String?
    public let entityId: String?
    public let recommendationPostId: String?
    public let errorCode: RssFeedImportErrorCode?
    public let topicSlug: String?

    public var isRetrying: Bool {
        status == .pending &&
            (error?.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty == false || errorCode != nil)
    }
}

public struct TopicImportResponse: Codable, Sendable, Equatable {
    public let results: [ImportResult]
}

public struct RssFeedImportSummary: Codable, Sendable, Equatable {
    public let id: String
    public let totalRows: Int
    public let skippedRows: Int
    public let completedRows: Int
    public let failedRows: Int
    public let pendingRows: Int
    public let completedAt: Date?
    public let createdAt: Date
}

public struct RssFeedImportSubmission: Codable, Sendable, Equatable {
    public let `import`: RssFeedImportSummary
    public let statusUrl: String
}

public struct RssFeedImportStatus: Codable, Sendable, Equatable {
    public let `import`: RssFeedImportSummary
    public let rows: [ImportResult]
    public let pageInfo: Page<ImportResult>.PageInfo

    public init(
        import summary: RssFeedImportSummary, rows: [ImportResult],
        pageInfo: Page<ImportResult>.PageInfo = .init(hasNextPage: false)
    ) {
        self.import = summary
        self.rows = rows
        self.pageInfo = pageInfo
    }
}
