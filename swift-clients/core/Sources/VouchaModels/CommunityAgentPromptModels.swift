import Foundation

public struct CommunityAgentPrompt: Codable, Identifiable, Sendable {
    public let id: String
    public let communityId: String
    @RequiredNullable
    public var createdById: String?
    public let isSlotAllocated: Bool
    @RequiredNullable
    public var activatedAt: Date?
    @RequiredNullable
    public var deactivatedAt: Date?
    @RequiredNullable
    public var deletedAt: Date?
    @RequiredNullable
    public var deletedById: String?
    public let agentId: String
    public private(set) var prompt: String
    public let modelName: String
    public let modelProvider: String
    public let createdAt: Date
    public let updatedAt: Date
    public private(set) var automodAction: CommunityAutomodActionSetting
    public let canEditText: Bool

    /// The rule as it is once `edit` is saved.
    public func applying(_ edit: CommunityAgentPromptEdit) -> Self {
        var copy = self
        copy.prompt = edit.prompt ?? prompt
        copy.automodAction = edit.automodAction ?? automodAction
        return copy
    }
}

public struct CommunityAgentPromptSlotInfo: Codable, Sendable {
    public let used: Int
    public let limit: Int
    public let remaining: Int
    public let limitsByPlan: CommunityAgentPromptPlanLimits
}

public struct CommunityAgentPromptPlanLimits: Codable, Sendable {
    public let plus: Int
    public let pro: Int
}

public struct CommunityAgentPromptPageInfo: Codable, Sendable {
    public let hasNextPage: Bool
    @RequiredNullable
    public var startCursor: String?
    @RequiredNullable
    public var endCursor: String?
}

public enum CommunityAgentPromptHistoryAction: String, Codable, Sendable {
    case created
    case updated
    case deleted
    case allocated
    case deallocated
    case deactivated
}

public struct CommunityAgentPromptHistoryChangedBy: Codable, Sendable {
    public let id: String
    public let username: String?
}

public struct CommunityAgentPromptFieldChange: Codable, Sendable {
    public let previous: DecodedJSONValue
    public let next: DecodedJSONValue
}

public struct CommunityAgentPromptHistoryEntry: Codable, Identifiable, Sendable {
    public let id: String
    public let agentPromptId: String
    public let communityId: String
    public let action: CommunityAgentPromptHistoryAction
    public let changedBy: CommunityAgentPromptHistoryChangedBy?
    public let previousFields: [String: DecodedJSONValue]
    public let nextFields: [String: DecodedJSONValue]
    public let changedFields: [String: CommunityAgentPromptFieldChange]
    public let createdAt: Date
}
