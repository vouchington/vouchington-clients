/// Whether a history entry has a title to show. It says nothing about whether the post is published.
public enum CommunityModlogTitleState: String, Codable, Sendable {
    case shown, deleted, unavailable

    /// A state this build does not know has no title it can safely show.
    public init(from decoder: any Decoder) throws {
        let rawValue = try decoder.singleValueContainer().decode(String.self)
        self = Self(rawValue: rawValue) ?? .unavailable
    }
}

public struct CommunityModlogPost: Codable, Identifiable, Sendable {
    public let id: String
    public let postType: PostType
    public let titleState: CommunityModlogTitleState
    @RequiredNullable
    public var title: String?
    @RequiredNullable
    public var declaredLanguage: String?
    @RequiredNullable
    public var linguaRsDetectedLanguage: String?
    /// False when this viewer cannot open the post, so the title is not a link.
    public let canOpen: Bool
    @RequiredNullable
    public var slug: String?
    @RequiredNullable
    public var rootPostId: String?
    @RequiredNullable
    public var rootPostType: PostType?
    @RequiredNullable
    public var rootSlug: String?
    /// Set only when reinstating through automod feedback would restore the post.
    @RequiredNullable
    public var reinstateSourceKey: String?
}

public struct CommunityModlogAutomodRule: Codable, Sendable {
    /// Nil when the wording of that time is not recorded.
    @RequiredNullable
    public var ruleText: String?
}
