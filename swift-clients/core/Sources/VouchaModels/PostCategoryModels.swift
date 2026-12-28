public struct PostExplicitCategory: Codable, Equatable, Sendable {
    public let type: String
    public let topicId: String?
    public let topicName: String?
    public let hashtag: String?

    private enum CodingKeys: String, CodingKey {
        case type
        case topicId
        case topicName
        case hashtag
    }
}

public struct PostHashtag: Codable, Equatable, Sendable {
    public let id: String
    public let key: String
    public let displayToken: String
    public let topicId: String?

    private enum CodingKeys: String, CodingKey {
        case id, key, displayToken, topicId
    }
}
