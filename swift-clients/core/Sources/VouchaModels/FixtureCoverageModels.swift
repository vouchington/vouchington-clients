import Foundation

public struct FixtureReference: Codable, Identifiable, Sendable {
    public let id: String
}

public struct Hostname: Codable, Identifiable, Sendable {
    public let entityType: String?
    public let id: String
    public let hostname: String
    @RequiredNullable
    public var topicId: String?
    public let blocked: Bool?
    public let crawlable: Bool?
    public let linkRelFollow: Bool?
    public let skipWebRisk: Bool?
    public let votesCountDown: Int?
    public let votesCountUp: Int?
    public let votesScoreNet: Int?

    private enum CodingKeys: String, CodingKey {
        case entityType = "__entityType"
        case id
        case hostname
        case topicId
        case blocked = "isBlocked"
        case crawlable = "isCrawlable"
        case linkRelFollow = "shouldFollowLinkRel"
        case skipWebRisk = "shouldSkipWebRisk"
        case votesCountDown, votesCountUp, votesScoreNet
    }
}

public struct Url: Codable, Identifiable, Sendable {
    public let entityType: String?
    public let id: String
    public let hostname: Hostname?
    @RequiredNullable
    public var canonicalUrlId: String?
    public let pathname: String
    public let searchParams: [String: String]?
    public let url: String

    private enum CodingKeys: String, CodingKey {
        case entityType = "__entityType"
        case id
        case hostname
        case canonicalUrlId
        case pathname
        case searchParams
        case url
    }
}
