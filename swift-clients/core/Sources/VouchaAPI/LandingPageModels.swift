import Foundation
import VouchaModels

public struct ProfileLink: Codable, Identifiable, Sendable {
    public let id: String
    public let userId: String
    public let linkType: String
    public let sortOrder: Int
    public let urlId: String?
    public let url: String?
    public let handle: String?
    public let name: String?
    public let imageId: String?
    public let createdAt: Date
    public let updatedAt: Date
}

public struct LandingPageSummary: Codable, Identifiable, Sendable {
    public let id: String
    public let userId: String
    public let title: String
    public let subtitle: String?
    public let slug: String
    public let isDefault: Bool
    public let createdAt: Date
    public let updatedAt: Date
}

public struct LandingPageListResponse: Codable, Sendable {
    public let results: [LandingPageSummary]
    public let pageInfo: Page<LandingPageSummary>.PageInfo
}

public struct LandingPageDetail: Codable, Identifiable, Sendable {
    public let id: String
    public let userId: String
    public let title: String
    public let subtitle: String?
    public let slug: String
    public let isDefault: Bool
    public let createdAt: Date
    public let updatedAt: Date
    public let items: [LandingPageItem]
}

public struct LandingPageReview: Codable, Identifiable, Sendable {
    public let id: String
    public let title: String
    public let slug: String?
    public let markdown: String
    public let createdAt: Date
    public let reviewTopicRatings: [LandingPageReviewTopicRating]
    @RequiredNullable
    public var declaredLanguage: String?
    @RequiredNullable
    public var linguaRsDetectedLanguage: String?
}

public struct LandingPageReviewTopicRating: Codable, Sendable {
    public let topicId: String
    public let topicName: String
    public let topicSlug: String
    public let rating: Int
    public let orderIndex: Int
}

public struct LandingPageReferralLink: Codable, Identifiable, Sendable {
    public let id: String
    public let referralProgramId: String
    public let referralProgramName: String
    public let referralProgramSlug: String
    public let label: String?
    public let url: String
}

public struct LandingPageTopic: Codable, Identifiable, Sendable {
    public let id: String
    public let name: String
    public let slug: String
    public let topicType: String
}

public struct LandingPageCandidatePageInfo: Codable, Sendable {
    public let hasNextPage: Bool
    @RequiredNullable public var startCursor: String?
    @RequiredNullable public var endCursor: String?
}
