import Foundation
import VouchaModels

struct CommunityAiAgentEntitlement: Codable {
    let allowed: Bool
    let reason: String?
}

struct CommunityAiAgent: Codable {
    let slug: String
    let agentId: String
    let systemUserId: String
    let systemUsername: String
    let labelTopicSlugs: [String]
    let enabled: Bool
    let alwaysOn: Bool
    let enabledAt: Date?
    let enabledById: String?
    let entitlement: CommunityAiAgentEntitlement
}

struct CommunityAiAgentsResponse: Codable {
    let communityAiAgents: [CommunityAiAgent]
}

struct CommunityAiAgentResponse: Codable {
    let communityAiAgent: CommunityAiAgent
}

enum CommunityAgentPromptHistoryAction: String, Codable {
    case created
    case updated
    case deleted
    case allocated
    case deallocated
    case deactivated
}

struct CommunityAgentPromptHistoryChangedBy: Codable {
    let id: String
    let username: String?
}

struct CommunityAgentPromptFieldChange: Codable {
    let previous: DecodedJSONValue
    let next: DecodedJSONValue
}

struct CommunityAgentPromptHistoryEntry: Codable, Identifiable {
    let id: String
    let agentPromptId: String
    let communityId: String
    let action: CommunityAgentPromptHistoryAction
    let changedBy: CommunityAgentPromptHistoryChangedBy?
    let previousFields: [String: DecodedJSONValue]
    let nextFields: [String: DecodedJSONValue]
    let changedFields: [String: CommunityAgentPromptFieldChange]
    let createdAt: Date
}

struct CommunityAgentPromptHistoryResponse: Codable {
    let entries: [CommunityAgentPromptHistoryEntry]
    let nextCursor: String?
}

struct CommunitySavedReply: Codable, Identifiable {
    let id: String
    let communityId: String
    let title: String
    let body: String
    let orderIndex: Int
    let createdById: String?
    let createdAt: Date
    let updatedAt: Date
    @RequiredNullable
    var deletedAt: Date?
}

struct CommunitySavedRepliesResponse: Codable {
    let results: [CommunitySavedReply]
    let pageInfo: Page<CommunitySavedReply>.PageInfo
}

struct CommunitySavedReplyResponse: Codable {
    let reply: CommunitySavedReply
}

struct CommunityWarning: Codable, Identifiable {
    let id: String
    @RequiredNullable
    var caseId: String?
    @RequiredNullable
    var communityId: String?
    @RequiredNullable
    var issuedById: String?
    let issuedByUsername: String?
    let reason: String
    @RequiredNullable
    var publicMessage: String?
    @RequiredNullable
    var reportId: String?
    @RequiredNullable
    var userId: String?
    let communitySlug: String?
    let createdAt: Date
    @RequiredNullable
    var revokedAt: Date?
    @RequiredNullable
    var revokedById: String?
}

struct CommunityWarningResponse: Codable {
    let warning: CommunityWarning
}
