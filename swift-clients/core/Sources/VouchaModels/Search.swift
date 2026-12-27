public enum OmnisearchGroup: String, CaseIterable, Sendable {
    case people, sources, lists
}

public struct OmnisearchResponse: Codable, Sendable {
    public let topics: [OmnisearchTopic]
    public let posts: [OmnisearchPost]
    public let news: [OmnisearchNewsItem]
    public let domains: [OmnisearchDomain]
    public let communities: [OmnisearchCommunity]
    public let people: [OmnisearchPerson]
    public let sources: [OmnisearchSource]
    public let lists: [OmnisearchList]
    public let postsPageInfo: Page<OmnisearchPost>.PageInfo?
}

public struct OmnisearchTopic: Codable, Identifiable, Sendable {
    public let id: String
    public let name: String
    public let slug: String
    public let topicType: String
}

public struct OmnisearchPost: Codable, Identifiable, Sendable {
    public let id: String
    public let postType: String
    public let title: String
    public let authoredTitle: String?
    public let declaredLanguage: String?
    public let linguaRsDetectedLanguage: String?
}

public struct OmnisearchNewsItem: Codable, Identifiable, Sendable {
    public let id: String
    public let url: String
    public let title: String
    public let feedTitle: String
}

public struct OmnisearchDomain: Codable, Identifiable, Sendable {
    public let id: String
    public let hostname: String
}

public struct OmnisearchCommunity: Codable, Identifiable, Sendable {
    public let id: String
    public let name: String
    public let slug: String
    public let bookmarked: Bool
}

public struct OmnisearchPerson: Codable, Identifiable, Sendable {
    public let id: String
    public let username: String
}

public struct OmnisearchSource: Codable, Identifiable, Sendable {
    public struct Link: Codable, Sendable {
        public let url: String
    }

    public let id: String
    @RequiredNullable
    public var title: String?
    public let feedType: String
    public let rssFeedUrl: Link
    @RequiredNullable
    public var homePageUrl: Link?
    public let topic: OmnisearchTopic
}

public struct OmnisearchList: Codable, Identifiable, Sendable {
    public let id: String
    public let name: String
}
