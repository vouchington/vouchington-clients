import Foundation
import VouchaModels

/// `POST /api/v1/posts` response for a `topic_recommendation` post.
struct TopicRecommendationPostEnvelope: Codable {
    let post: TopicRecommendationPost
    let postElection: PostElection?
    let electionVote: PostVote?
}

struct TopicRecommendationPost: Codable, Identifiable {
    let id: String
    let postType: PostType
    let slug: String?
    let title: String?
    let markdown: String?
    let isAnonymous: Bool?
    let createdById: String?
    @TolerantNullable
    var parentPostId: String?
    @TolerantNullable
    var rootPostId: String?
    let createdAt: Date?
    let updatedAt: Date?
    let topicRecommendation: TopicRecommendationDetails?
}

struct TopicRecommendationDetails: Codable {
    let postId: String?
    let status: String?
    let topicTitle: String?
    let topicSlug: String?
    let topicMarkdown: String?
    let topicType: String?
    let aliases: [String]?
    @TolerantNullable
    var hostname: TopicRecommendationHostname?
    @TolerantNullable
    var hostnameId: String?
    let hostnames: [TopicRecommendationHostname]?
    let landingPageUrls: [String]?
    @TolerantNullable
    var exampleReferralLink: String?
    @TolerantNullable
    var createdTopicId: String?
    @TolerantNullable
    var createdTopicSlug: String?
    @TolerantNullable
    var approvalErrorMessage: String?
    @TolerantNullable
    var rejectionReason: String?
    @TolerantNullable
    var reviewedAt: Date?
    @TolerantNullable
    var reviewedById: String?
}

struct TopicRecommendationHostname: Codable {
    let id: String?
    let hostname: String
}
