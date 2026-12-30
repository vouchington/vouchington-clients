import Foundation

public struct PostContributionLimit: Codable, Sendable {
    public let code: String
    public let message: String?
    public let retryAfterSeconds: Int?
    public let canUpgrade: Bool?

    public init(from decoder: Decoder) throws {
        let fields = try decoder.container(keyedBy: CodingKeys.self)
        code = try fields.decode(String.self, forKey: .code)
        message = try? fields.decode(String.self, forKey: .message)
        retryAfterSeconds = try? fields.decode(Int.self, forKey: .retryAfterSeconds)
        canUpgrade = try? fields.decode(Bool.self, forKey: .canUpgrade)
    }
}

private struct PostingLimitEnvelope: Decodable {
    let error: PostContributionLimit
}

public extension ContributionAdmissionFailure {
    var postingLimit: PostContributionLimit? {
        guard statusCode == 429, code == "POSTING_COOLDOWN" || code == "CONTRIBUTION_QUOTA_EXCEEDED",
              let payload = (try? APIClient.makeDecoder().decode(PostingLimitEnvelope.self, from: responseBody))?.error
              ?? (try? APIClient.makeDecoder().decode(PostContributionLimit.self, from: responseBody)),
              payload.code == code else { return nil }
        return payload
    }
}
