import Foundation
import VouchaModels

public struct CreateRewardsProgramStatusBody: Encodable, Sendable {
    public let rewardsProgramStatusId: String

    public init(rewardsProgramStatusId: String) {
        self.rewardsProgramStatusId = rewardsProgramStatusId
    }

    private enum CodingKeys: String, CodingKey {
        case rewardsProgramStatusId = "rewardsProgramStatusTopicId"
    }
}

public struct UpdateRewardsProgramStatusBody: Encodable, Sendable {
    public let since: NullableValue<LocalDate>?
    public let until: NullableValue<LocalDate>?

    public init(since: NullableValue<LocalDate>? = nil, until: NullableValue<LocalDate>? = nil) {
        self.since = since
        self.until = until
    }

    private enum CodingKeys: String, CodingKey {
        case since = "startedOn"
        case until = "expiresOn"
    }
}

public extension Endpoint {
    static func rewardsProgramStatuses(after: String? = nil, limit: Int = 25) -> Endpoint {
        pagedGet(path: "/api/v1/my/rewards-program-statuses", after: after, limit: limit)
    }

    static func createRewardsProgramStatus(
        body: CreateRewardsProgramStatusBody,
        idempotencyKey: String = UUID().uuidString.lowercased()
    ) -> Endpoint {
        Endpoint(
            .POST,
            path: "/api/v1/my/rewards-program-statuses",
            headers: ["Idempotency-Key": idempotencyKey],
            body: body
        )
    }

    static func updateRewardsProgramStatus(id: String, body: UpdateRewardsProgramStatusBody) -> Endpoint {
        Endpoint(.PATCH, path: "/api/v1/my/rewards-program-statuses/\(pathSegment(id))", body: body)
    }

    static func deleteRewardsProgramStatus(id: String) -> Endpoint {
        Endpoint(.DELETE, path: "/api/v1/my/rewards-program-statuses/\(pathSegment(id))")
    }

    static func rewardsProgramStatusTopics(query: String, limit: Int = 10) -> Endpoint {
        topics(query: query, topicTypes: ["rewards_program_status"], limit: limit)
    }
}
