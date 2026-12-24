import Foundation

/// A staff appeal response. Its `appellant_user_id` may be null, but must be present.
public struct ModerationAppealEnvelope: Codable, Sendable {
    public let appeal: ModerationAppeal

    private enum CodingKeys: String, CodingKey {
        case appeal
    }

    private enum AppellantKey: String, CodingKey {
        case appellantUserId
    }

    public init(from decoder: any Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        appeal = try container.decode(ModerationAppeal.self, forKey: .appeal)
        let fields = try container.nestedContainer(keyedBy: AppellantKey.self, forKey: .appeal)
        guard fields.contains(.appellantUserId) else {
            throw DecodingError.keyNotFound(AppellantKey.appellantUserId, .init(
                codingPath: fields.codingPath,
                debugDescription: "A staff appeal requires appellant_user_id, which may be null."
            ))
        }
    }

    public func encode(to encoder: any Encoder) throws {
        var container = encoder.container(keyedBy: CodingKeys.self)
        try container.encode(appeal, forKey: .appeal)
        if appeal.appellantUserId == nil {
            var fields = container.nestedContainer(keyedBy: AppellantKey.self, forKey: .appeal)
            try fields.encodeNil(forKey: .appellantUserId)
        }
    }
}
