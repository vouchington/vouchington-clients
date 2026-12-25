/// An experience a review links to, as the post response lists it.
public struct ReviewLinkedExperience: Codable, Sendable, Identifiable, Equatable {
    public let id: String
    public let title: String
    public let linguaRsDetectedLanguage: String?
    /// The latest experiences in this one's series, when it has one.
    public let seriesPreview: [ExperienceSeriesMember]?

    public init(
        id: String,
        title: String,
        linguaRsDetectedLanguage: String?,
        seriesPreview: [ExperienceSeriesMember]? = nil
    ) {
        self.id = id
        self.title = title
        self.linguaRsDetectedLanguage = linguaRsDetectedLanguage
        self.seriesPreview = seriesPreview
    }

    /// By ID, like a series member, so the post screen reads the post it was opened with.
    public var path: String {
        "/experience/\(id)"
    }
}

/// One page of the member's own experiences from `GET /api/v1/posts`.
public struct AuthorExperiencesPage: Decodable, Sendable {
    public let results: [PostThreadResult]
    public let pageInfo: PostThreadPageInfo
    public let posts: [String: Post]
}
