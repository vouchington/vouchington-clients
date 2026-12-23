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

public enum CommunityAutomodActionSourceType: String, Codable, Sendable {
    case agentModeration = "agent_moderation"
    case openAIOmni = "openai_omni"
    case spamDetection = "spam_detection"
    case communityPrompt = "community_prompt"
}

/// The server may add states, so an unrecognized raw value must decode and stay readable.
public struct CommunityAutomodActionCurrentState: RawRepresentable, Codable, Hashable, Sendable {
    public let rawValue: String

    public init(rawValue: String) {
        self.rawValue = rawValue
    }

    public static let rejected = Self(rawValue: "rejected")
    public static let inReview = Self(rawValue: "in_review")
    public static let unpublished = Self(rawValue: "unpublished")
    /// The post waits in the approval queue, and its recent action takes a label only.
    public static let held = Self(rawValue: "held")
}

public enum CommunityAutomodTrainingLabel: String, Codable, Sendable {
    case truePositive = "true_positive"
    case falsePositive = "false_positive"
    case falseNegativeCandidate = "false_negative_candidate"
    case trueNegative = "true_negative"
    case accepted
    case edited
    case rejected
    case notApplicable = "not_applicable"
}

public struct CommunityAutomodAction: Codable, Sendable {
    public let sourceKey: String
    public let sourceType: CommunityAutomodActionSourceType
    public let postId: String
    public let communityId: String
    public let agentModerationId: String?
    public let moderatorSlug: String?
    public let title: String
    public let authoredTitle: String?
    @RequiredNullable
    public var declaredLanguage: String?
    @RequiredNullable
    public var linguaRsDetectedLanguage: String?
    public let markdownPreview: String
    public let postType: String
    public let postHref: String
    public let createdAt: Date
    public let actionAt: Date
    public let confidenceScore: Double?
    public let isFlagged: Bool
    public let categories: [String]
    public let modelOutput: DecodedJSONValue
    public let currentState: CommunityAutomodActionCurrentState
    public let feedbackLabel: CommunityAutomodTrainingLabel?
    @RequiredNullable
    public var automodAction: CommunityAutomodActionSetting?
    /// The community rule the action applied, as its owner wrote it.
    @RequiredNullable
    public var ruleText: String?
}

public enum CommunityAutomodFeedbackOutcome: String, Codable, Sendable {
    case falsePositive = "false_positive"
    case truePositive = "true_positive"
}

public enum CommunityAutomodFeedbackAction: String, Codable, Sendable {
    case reinstate
    case keepRemoved = "keep_removed"
    case labelOnly = "label_only"
}

public struct CommunityAutomodFeedbackInput: Codable, Sendable {
    public let outcome: CommunityAutomodFeedbackOutcome
    public let action: CommunityAutomodFeedbackAction
    public let reasonCode: String?
    public let note: String?
}

public struct CommunityAutomodSimulationResult: Codable, Sendable {
    public let postId: String
    public let title: String
    @RequiredNullable
    public var declaredLanguage: String?
    @RequiredNullable
    public var linguaRsDetectedLanguage: String?
    public let postType: String
    public let approvedAt: Date
    public let contentExcerpt: String
    public let flagged: Bool
}

public struct CommunityAutomodFalsePositiveEstimate: Codable, Sendable {
    public let sampledFlaggedCount: Int
    public let sampledApprovedCount: Int
    public let rate: Double?
}

public struct CommunityAutomodSimulation: Codable, Sendable {
    public struct Summary: Codable, Sendable {
        public let promptId: String
        public let timeWindowHours: Int
        public let sampleCount: Int
        public let wouldFlagCount: Int
        public let automodAction: CommunityAutomodActionSetting
        public let falsePositiveEstimate: CommunityAutomodFalsePositiveEstimate?
    }

    public let simulation: Summary
    public let results: [CommunityAutomodSimulationResult]
}
