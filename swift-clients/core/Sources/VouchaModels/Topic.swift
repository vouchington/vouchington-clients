import Foundation

public struct Topic: Codable, Identifiable, Sendable {
    public let entityType: String?
    public let id: String
    public let name: String
    public let slug: String
    public let markdown: String?
    public let topicType: String
    @TolerantNullable public var experienceTemplateKey: String?
    public var defaultSubpage: String?
    public let aliases: [String]?
    public let allowReviews: Bool?
    public let noindex: Bool?
    @RequiredNullable
    public var hostnameId: String?
    @RequiredNullable
    public var hostname: TopicHostname?
    @RequiredNullable
    public var logoImageId: String?
    @RequiredNullable
    public var heroImageId: String?
    @TolerantNullable
    public var logoImagePlacement: ImagePlacement?
    @TolerantNullable
    public var heroImagePlacement: ImagePlacement?
    @RequiredNullable
    public var homepageUrlId: String?
    @RequiredNullable
    public var linguaRsDetectedLanguage: String?
    @RequiredNullable
    public var referralProgramId: String?
    @TolerantNullable
    public var referralProgramSlug: String?
    @RequiredNullable
    public var rewardsProgramId: String?
    public let createdAt: Date?
    public let createdBy: PublicUser?
    public let updatedBy: PublicUser?
    public let election: TopicElection?
    public let provenance: PublicContentProvenance?
    public let staffProvenance: StaffContentProvenance?

    private enum CodingKeys: String, CodingKey {
        case entityType = "__entityType"
        case id, name, slug, markdown, topicType, experienceTemplateKey, defaultSubpage, aliases, hostnameId, hostname
        case allowReviews = "shouldAllowReviews"
        case noindex = "isNoindexed"
        case logoImageId, heroImageId, logoImagePlacement, heroImagePlacement
        case homepageUrlId, linguaRsDetectedLanguage, referralProgramId
        case referralProgramSlug, rewardsProgramId, createdAt, createdBy, updatedBy
        case election, provenance, staffProvenance
    }
}

public struct TopicHostname: Codable, Identifiable, Sendable {
    public let id: String
    public let hostname: String
    public let topicId: String?
}

public struct TopicReference: Codable, Identifiable, Sendable {
    public let entityType: String?
    @TolerantNullable public var createdAt: Date?
    @TolerantNullable public var experienceTemplateKey: String?
    @TolerantNullable public var homepageUrlId: String?
    @TolerantNullable public var hostnameId: String?
    public let isNoindexed: Bool?
    @TolerantNullable public var linguaRsDetectedLanguage: String?
    @TolerantNullable public var markdown: String?
    @TolerantNullable public var referralProgramId: String?
    @TolerantNullable public var referralProgramSlug: String?
    @TolerantNullable public var rewardsProgramId: String?
    public let shouldAllowReviews: Bool?

    private enum CodingKeys: String, CodingKey {
        case entityType = "__entityType"
        case id, name, slug, topicType, createdBy, updatedBy, createdAt, experienceTemplateKey
        case homepageUrlId, hostnameId, isNoindexed, linguaRsDetectedLanguage, markdown
        case referralProgramId, referralProgramSlug, rewardsProgramId, shouldAllowReviews
    }

    public let id: String
    public let name: String
    public let slug: String
    public let topicType: String
    public let createdBy: PublicUser?
    public let updatedBy: PublicUser?
}

public struct TopicEnvelope: Codable, Sendable {
    public let topic: Topic
}

public struct TopicSearchResult: Codable, Identifiable, Sendable {
    public let entityType: String
    public let id: String
    public let name: String?
    public let slug: String?
    public let topicType: String?

    private enum CodingKeys: String, CodingKey {
        case entityType = "__entityType"
        case id, name, slug, topicType
    }
}

public struct TopicSearchResponse: Codable, Sendable {
    public var countsAreMinimum: Bool?
    public let results: [TopicSearchResult]
    public let pageInfo: Page<TopicSearchResult>.PageInfo
    public let topics: [String: Topic]
    public let topicMetrics: [String: DecodedJSONValue]?
    public let topicElections: [String: RssFeedElectionSummary]?
    public let electionVotes: [String: ElectionVote]?
    @TolerantNullable
    public var bookmarks: [String: [String: Bool]]?
    @TolerantNullable
    public var markdownToHtml: [String: String]?

    enum CodingKeys: String, CodingKey {
        case countsAreMinimum
        case results
        case pageInfo
        case topics
        case topicMetrics = "topicsMetrics"
        case topicElections
        case electionVotes, bookmarks, markdownToHtml
    }
}

public struct TopicAdditionalHostname: Codable, Identifiable, Sendable {
    public let hostnameId: String
    public let hostname: String
    public let topicId: String?
    public let createdAt: Date?

    public var id: String {
        hostnameId
    }
}

public struct TopicAlias: Codable, Identifiable, Sendable, Equatable {
    public let id: String
    public let alias: String
    public let topicId: String?
}

public struct TopicAdditionalHostnamesResponse: Codable, Sendable {
    public let results: [TopicAdditionalHostname]
    public let pageInfo: Page<TopicAdditionalHostname>.PageInfo
}
