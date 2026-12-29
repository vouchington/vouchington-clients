import Foundation

public struct PostContributionLimit: Codable, Sendable {
    public let code: String
    public let message: String?
    public let retryAfterSeconds: Int?
    public let canUpgrade: Bool?
}

public extension ContributionAdmissionFailure {
    var postingLimit: PostContributionLimit? {
        guard statusCode == 429, code == "POSTING_COOLDOWN" || code == "CONTRIBUTION_QUOTA_EXCEEDED",
              let payload = try? APIClient.makeDecoder().decode(PostContributionLimit.self, from: responseBody),
              payload.code == code else { return nil }
        return payload
    }
}
