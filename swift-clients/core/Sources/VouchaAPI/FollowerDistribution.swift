import Foundation

public enum FollowerDistributionAudience: String, Codable, Sendable {
    case allFollowers = "all_followers"
    case selectedFollowers = "selected_followers"
}

public enum FollowerDistributionRequestError: Error, Equatable, Sendable {
    case emptySelectedRecipients
    case duplicateSelectedRecipients
    case invalidRecipientId
}

public struct FollowerDistributionRequest: Encodable, Sendable {
    public static let allFollowers = Self(audience: .allFollowers, recipientUserIds: nil)
    public static func allFollowers(note: String?) -> Self {
        Self(audience: .allFollowers, recipientUserIds: nil, note: note)
    }

    private let note: String?
    private let audience: FollowerDistributionAudience
    private let recipientUserIds: [String]?

    public init(selectedRecipientIds: [String], note: String? = nil) throws {
        guard !selectedRecipientIds.isEmpty else {
            throw FollowerDistributionRequestError.emptySelectedRecipients
        }
        guard Set(selectedRecipientIds).count == selectedRecipientIds.count else {
            throw FollowerDistributionRequestError.duplicateSelectedRecipients
        }
        guard selectedRecipientIds.allSatisfy({ UUID(uuidString: $0) != nil }) else {
            throw FollowerDistributionRequestError.invalidRecipientId
        }
        self.init(audience: .selectedFollowers, recipientUserIds: selectedRecipientIds, note: note)
    }

    private init(audience: FollowerDistributionAudience, recipientUserIds: [String]?, note: String? = nil) {
        self.note = note
        self.audience = audience
        self.recipientUserIds = recipientUserIds
    }

    public func encode(to encoder: Encoder) throws {
        enum CodingKeys: String, CodingKey {
            case audience, note
            case recipientUserIds = "recipient_user_ids"
        }
        var container = encoder.container(keyedBy: CodingKeys.self)
        try container.encodeIfPresent(note, forKey: .note)
        try container.encode(audience, forKey: .audience)
        if let recipientUserIds {
            try container.encode(recipientUserIds, forKey: .recipientUserIds)
        }
    }
}

public struct FollowerDistributionAcceptedResponse: Codable, Sendable, Equatable {
    public let status: String
    public let distributionId: String
}

public extension Endpoint {
    static func deleteShare(distributionId: String) -> Endpoint {
        Endpoint(.DELETE, path: "/api/v1/shares/\(pathSegment(distributionId))")
    }
}
