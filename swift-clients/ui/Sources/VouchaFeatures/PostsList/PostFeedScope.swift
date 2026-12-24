import VouchaLocalization

/// The ways to split the post feed, in the web's order. Following is the unfiltered feed.
public enum PostFeedScope: String, CaseIterable, Identifiable, Sendable {
    case following = "any"
    case people = "follow_users"
    case topics = "follow_topics"
    case communities = "follow_communities"

    public var id: String {
        rawValue
    }

    /// The scope a link opens. Every other post feed path is the unfiltered feed.
    public init(routePath: String?) {
        self = switch routePath {
        case "/feed/posts/friends": .people
        case "/feed/posts/communities": .communities
        case "/feed/posts/topics": .topics
        default: .following
        }
    }

    public var titleKey: UiMessageKey {
        switch self {
        case .following: .extractedLibFeedRouteConfigDataFollowing344b4271
        case .people: .nativeSwiftRouteFamilyDirectoryPeopleTitle
        case .communities: .nativeSwiftNavigationTitlesCommunities
        case .topics: .nativeSwiftNavigationTitlesTopics
        }
    }
}
