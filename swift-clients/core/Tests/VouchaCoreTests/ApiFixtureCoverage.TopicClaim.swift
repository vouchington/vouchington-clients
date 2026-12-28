import Foundation
import VouchaModels

struct TopicClaim: Codable, Identifiable {
    let id: String
    let topicName: String
    @RequiredNullable
    var claimantUsername: String?
    let claimantIsDeleted: Bool
    @RequiredNullable
    var claimantDisplayName: String?
    let topicId: String
    let claimantUserId: String
    @RequiredNullable
    var verificationMethod: String?
    let claimedRole: String
    let evidence: String
    @RequiredNullable
    var submittedAt: String?
    @RequiredNullable
    var verifiedAt: String?
    @RequiredNullable
    var verifiedById: String?
    @RequiredNullable
    var rejectedAt: String?
    @RequiredNullable
    var rejectedById: String?
    @RequiredNullable
    var rejectionReason: String?
    @RequiredNullable
    var revokedAt: String?
    @RequiredNullable
    var revokedById: String?
    @RequiredNullable
    var revocationReason: String?
    @RequiredNullable
    var verificationHostnameId: String?
    @RequiredNullable
    var verificationTokenIssuedAt: String?
    @RequiredNullable
    var domainVerifiedAt: String?
    let createdAt: String
    let updatedAt: String
    let state: String?
}

struct PendingTopicClaimsResponse: Codable {
    let claims: [TopicClaim]
    let pageInfo: Page<TopicClaim>.PageInfo
}

struct TopicClaimResponse: Codable {
    let claim: TopicClaim
}
