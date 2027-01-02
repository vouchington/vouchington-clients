public extension ProductEvent {
    enum ReadingList: Sendable, Equatable {
        case news, feedNews, topicNews(String), communityNews(String)
        case posts, feedPosts, topicPosts(String), communityPosts(String), profilePosts(String)
        case topics, sources, communities

        var kind: String {
            switch self {
            case .news: "news"
            case .feedNews: "feed_news"
            case .topicNews: "topic_news"
            case .communityNews: "community_news"
            case .posts: "posts"
            case .feedPosts: "feed_posts"
            case .topicPosts: "topic_posts"
            case .communityPosts: "community_posts"
            case .profilePosts: "profile_posts"
            case .topics: "topics"
            case .sources: "sources"
            case .communities: "communities"
            }
        }

        var id: String? {
            switch self {
            case let .topicNews(id), let .communityNews(id), let .topicPosts(id),
                 let .communityPosts(id), let .profilePosts(id): id
            default: nil
            }
        }

        var itemKind: String {
            switch self {
            case .news, .feedNews, .topicNews, .communityNews: "rss_feed_item"
            case .posts, .feedPosts, .topicPosts, .communityPosts, .profilePosts: "post"
            case .topics: "topic"
            case .sources: "rss_feed"
            case .communities: "community"
            }
        }
    }
}
