import Foundation

public struct CommunityResponse: Codable, Sendable {
    public let community: Community
    public let communityMetrics: CommunityMetrics?
    public let membership: CommunityMember?
    public let user: CommunityOwner?
    public let hasPendingApplication: Bool?
    public let hasActiveBan: Bool?
}

public struct CommunityOwner: Codable, Identifiable, Sendable {
    public let id: String
    public let username: String?
    public let accountType: AccountType?

    public func encode(to encoder: any Encoder) throws {
        var container = encoder.container(keyedBy: CodingKeys.self)
        try container.encode(id, forKey: .id)
        try container.encodeIfPresent(username, forKey: .username)
        try container.encode(accountType, forKey: .accountType)
    }

    private enum CodingKeys: String, CodingKey {
        case id, username, accountType
    }
}

public struct CommunitiesSearchResult: Codable, Identifiable, Sendable {
    public let id: String
    public let entityType: String?

    private enum CodingKeys: String, CodingKey {
        case id
        case entityType = "__entityType"
    }
}

public struct CommunitiesSearchResponse: Codable, Sendable {
    public let results: [CommunitiesSearchResult]
    public let pageInfo: Page<CommunitiesSearchResult>.PageInfo
    public let communities: [String: Community]
    public let communityMetrics: [String: CommunityMetrics]?
    public let users: [String: CommunityOwner]?
    public let communityMemberships: [String: CommunityMember]?
    public let pendingApplicationCommunityIds: [String]?
    public let activeBanCommunityIds: [String]?
    public let bookmarks: [String: [String: Bool]]?
}

public struct CommunityMembersResult: Codable, Identifiable, Sendable {
    public let id: String
}

public struct CommunityMembersResponse: Codable, Sendable {
    public let results: [CommunityMembersResult]
    public let pageInfo: Page<CommunityMembersResult>.PageInfo
    public let communityMembers: [String: CommunityMember]
    public let users: [String: PublicUser]
}

public struct CommunityApplicationQuestionsResponse: Codable, Sendable {
    public let questions: [CommunityApplicationQuestion]
}

public struct CommunityPinnedPostsResponse: Codable, Sendable {
    public let pinnedPosts: [CommunityPinnedPost]
}

public struct CommunityPendingReportsResponse: Codable, Sendable {
    public let reports: [CommunityPendingReport]
    public let pageInfo: Page<CommunityPendingReport>.PageInfo
}

public struct CommunityListItemCountsResponse: Codable, Sendable {
    public var countsAreMinimum: Bool?
    public let topic: Int
    public let rssFeed: Int
    public let post: Int
    public let urlHostname: Int
    public let url: Int

    public var counts: CommunityListItemCounts {
        CommunityListItemCounts(
            topic: topic,
            rssFeed: rssFeed,
            post: post,
            urlHostname: urlHostname,
            url: url
        )
    }
}

public struct CommunityListItemsResult: Codable, Identifiable, Sendable {
    public let id: String
}

public struct CommunityListItemsResponse: Codable, Sendable {
    public let results: [CommunityListItemsResult]
    public let pageInfo: Page<CommunityListItemsResult>.PageInfo
    public let communityListItems: [String: CommunityListItem]
}

public struct CommunityInvitesResult: Codable, Identifiable, Sendable {
    public let entityType: String?
    public let id: String

    private enum CodingKeys: String, CodingKey {
        case entityType = "__entityType"
        case id
    }
}

public struct CommunityInvitesResponse: Codable, Sendable {
    public let results: [CommunityInvitesResult]
    public let pageInfo: Page<CommunityInvitesResult>.PageInfo
    public let communityInvites: [String: CommunityInvite]
    public let users: [String: PublicUser]
}

public struct CreatedCommunityInviteResponse: Codable, Sendable {
    public let communityInvite: CreatedCommunityInvite
}

public struct CommunityInvitePreview: Codable, Sendable {
    @RequiredNullable
    public var name: String?
}

public struct CommunityInviteDecision: Codable, Sendable {
    @RequiredNullable
    public var communityId: String?
}

public struct CommunityInviteRedemptionResponse: Codable, Sendable {
    public let communityInvite: RedeemedCommunityInvite
}

public struct CommunityBansResult: Codable, Identifiable, Sendable {
    public let id: String
}

public struct CommunityBansResponse: Codable, Sendable {
    public let results: [CommunityBansResult]
    public let pageInfo: Page<CommunityBansResult>.PageInfo
    public let communityBans: [String: CommunityBan]
    public let users: [String: PublicUser]
}

public struct CommunityRestrictionsResult: Codable, Identifiable, Sendable {
    public let id: String
}

public struct CommunityRestrictionsResponse: Codable, Sendable {
    public let results: [CommunityRestrictionsResult]
    public let pageInfo: Page<CommunityRestrictionsResult>.PageInfo
    public let communityRestrictions: [String: CommunityRestriction]
}
