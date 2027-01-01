public struct RssFeedItemCategoryModel: Codable, Sendable {
    public let id: String?
    public let categoryText: String
    @RequiredNullable
    public var topic: TopicReference?
}

public struct RssFeedItemMediaContent: Codable, Sendable {
    public let url: String?
    public let type: String?
    public let medium: String?
    public let duration: Int?
}

public struct RssFeedItemDataModel: Codable, Sendable {
    public let title: String?
    public let mediaType: String?
    public let videoPlatform: String?
    /// Plain text. The body is rendered by the server into `content_html`.
    public let description: String?

    private enum CodingKeys: String, CodingKey {
        case title
        case mediaType
        case videoPlatform
        case description
    }

    public func encode(to encoder: any Encoder) throws {
        var object: [String: DecodedJSONValue] = [:]
        object["title"] = title.map(DecodedJSONValue.string)
        object["media_type"] = mediaType.map(DecodedJSONValue.string)
        object["video_platform"] = videoPlatform.map(DecodedJSONValue.string)
        object["description"] = description.map(DecodedJSONValue.string)
        var container = encoder.singleValueContainer()
        try container.encode(object)
    }
}

public struct RssFeedItemURLModel: Codable, Sendable {
    public let entityType: String?
    public let id: String?
    public let url: String
    public let pathname: String?
    public let searchParams: [String: String]?

    public init(url: String) {
        self.url = url
        entityType = nil
        id = nil
        pathname = nil
        searchParams = nil
    }

    private enum CodingKeys: String, CodingKey {
        case entityType = "__entityType"
        case id, url, pathname, searchParams
    }
}
