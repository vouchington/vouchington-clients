public struct PodcastChapter: Codable, Sendable {
    public let startSeconds: Double
    public let endSeconds: Double?
    public let title: String
    public let url: String?
    public let imageUrl: String?
    public let isVisible: Bool

    public var imageURL: String? {
        imageUrl
    }
}

public struct PodcastChapterResponse: Codable, Sendable {
    public let chapters: [PodcastChapter]
}
