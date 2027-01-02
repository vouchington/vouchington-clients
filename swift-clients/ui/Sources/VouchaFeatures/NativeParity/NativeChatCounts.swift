import VouchaLocalization
import VouchaModels

struct NativeChatCounts: Equatable {
    struct Row: Equatable {
        let label: UiMessageKey
        let count: UInt32
    }

    let heading: UiMessageKey
    let rows: [Row]

    static func platform(_ content: DecodedJSONValue) -> NativeChatMCPFact? {
        guard let stats = NativeChatMCPFact.decodeContent(PlatformStats.self, content),
              stats.success else { return nil }
        return .counts(.init(heading: .nativeMcpFactsReferencePlatformStats, rows: [
            Row(label: .nativeMcpFactsCountsTopics, count: stats.topicCount),
            Row(label: .nativeMcpFactsCountsEnabledRssFeeds, count: stats.rssFeedCount),
            Row(label: .nativeMcpFactsCountsPublicPosts, count: stats.postCount),
            Row(label: .nativeMcpFactsCountsReviews, count: stats.reviewCount),
            Row(label: .nativeMcpFactsCountsExperiences, count: stats.experienceCount),
            Row(label: .nativeMcpFactsCountsTrustedHostnames, count: stats.hostnameCount)
        ]))
    }

    static func community(_ content: DecodedJSONValue) -> NativeChatMCPFact? {
        guard let items = NativeChatMCPFact.decodeContent(ListItemCounts.self, content),
              items.success else { return nil }
        return .counts(.init(heading: .nativeMcpFactsCommunityListItemCounts, rows: [
            Row(label: .nativeMcpFactsCountsTopics, count: items.topic),
            Row(label: .nativeMcpFactsCountsRssFeeds, count: items.rssFeed),
            Row(label: .nativeMcpFactsCountsPosts, count: items.post),
            Row(label: .nativeMcpFactsCountsHostnames, count: items.urlHostname),
            Row(label: .nativeMcpFactsCountsUrls, count: items.url)
        ]))
    }
}

private struct PlatformStats: Decodable {
    let success: Bool
    let topicCount: UInt32
    let rssFeedCount: UInt32
    let postCount: UInt32
    let reviewCount: UInt32
    let experienceCount: UInt32
    let hostnameCount: UInt32
}

private struct ListItemCounts: Decodable {
    let success: Bool
    let topic: UInt32
    let rssFeed: UInt32
    let post: UInt32
    let urlHostname: UInt32
    let url: UInt32
}
