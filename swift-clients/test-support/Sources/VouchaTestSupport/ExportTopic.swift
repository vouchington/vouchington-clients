public struct ExportTopic: Codable, Sendable, Equatable {
    public let name: String
    public let slug: String
    public let topicType: String
    public init(name: String, slug: String, topicType: String) {
        self.name = name
        self.slug = slug
        self.topicType = topicType
    }
}
