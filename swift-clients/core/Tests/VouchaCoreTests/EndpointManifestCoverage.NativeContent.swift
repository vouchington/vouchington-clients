import VouchaAPI

extension EndpointManifestCoverage {
    static let nativeContentEndpoints: [ManifestRegisteredEndpoint] = [
        ManifestRegisteredEndpoint(id: "native.comments.post-detail.capped-metrics") {
            Endpoint.post(idOrSlug: "comment-root")
        },
        ManifestRegisteredEndpoint(id: "native.comments.post-detail.default") {
            Endpoint.post(idOrSlug: "comment-root")
        },
        ManifestRegisteredEndpoint(id: "native.posts.author-review.ratings") {
            Endpoint.post(idOrSlug: "two-topic-review")
        },
        ManifestRegisteredEndpoint(id: "native.posts.author-community-review.pending-approval") {
            Endpoint.post(idOrSlug: "waiting-community-post")
        },
        ManifestRegisteredEndpoint(id: "native.posts.author-community-review.community-rejected") {
            Endpoint.post(idOrSlug: "rejected-community-post")
        },
        ManifestRegisteredEndpoint(id: "native.posts.moderator-removed-community-post") {
            Endpoint.post(idOrSlug: "removed-community-post")
        },
        ManifestRegisteredEndpoint(id: "native.posts.author-community-review.automod-held") {
            Endpoint.post(idOrSlug: "waiting-community-post")
        },
        ManifestRegisteredEndpoint(id: "native.followed-list-feed.default") {
            Endpoint.followedListFeed()
        },
        ManifestRegisteredEndpoint(id: "native.lists.default") {
            Endpoint.lists()
        },
        ManifestRegisteredEndpoint(id: "native.list-items.default") {
            Endpoint.listItems(listId: "list-1")
        },
        ManifestRegisteredEndpoint(id: "native.lists-containing.default") {
            Endpoint.listsContaining(itemType: "rss_feed_item", entityId: "item-1")
        },
        ManifestRegisteredEndpoint(id: "native.list-import.default") {
            Endpoint.importCommunityList(listId: "list-1", communitySlug: "test-community")
        },
        ManifestRegisteredEndpoint(id: "native.landing-pages.default") {
            Endpoint.myLandingPages
        },
        ManifestRegisteredEndpoint(id: "native.landing-page-detail.default") {
            Endpoint.myLandingPage(id: "landing-page-1")
        },
        ManifestRegisteredEndpoint(id: "native.landing-page-analytics.default") {
            Endpoint.myLandingPageAnalytics(pageId: "landing-page-1")
        },
        ManifestRegisteredEndpoint(id: "native.landing-page-analytics.pending") {
            Endpoint.myLandingPageAnalytics(pageId: "landing-page-1")
        },
        ManifestRegisteredEndpoint(id: "native.admin-user-landing-pages.default") {
            Endpoint.adminUserLandingPages(userId: "user-abc")
        },
        ManifestRegisteredEndpoint(id: "native.admin-landing-page-analytics.default") {
            Endpoint.adminLandingPageAnalytics(username: "fixture-user", slug: "links")
        },
        ManifestRegisteredEndpoint(id: "native.landing-page-candidates.default") {
            Endpoint.myLandingPageCandidates
        },
        ManifestRegisteredEndpoint(id: "native.landing-page-items-mutation.default") {
            nativeLandingPageItemsMutationEndpoint()
        },
        ManifestRegisteredEndpoint(id: "native.landing-page-mutation.default") {
            Endpoint.updateMyLandingPage(
                id: "landing-page-1",
                body: LandingPageMetadataBody(title: "Updated Links", slug: "updated-links")
            )
        },
        ManifestRegisteredEndpoint(id: "native.users.profile.default") {
            Endpoint.user(idOrSlug: "alice", includeBio: true)
        },
        ManifestRegisteredEndpoint(id: "native.users.profile.restricted") {
            Endpoint.user(idOrSlug: "restricted", includeBio: true)
        },
        ManifestRegisteredEndpoint(id: "native.users.profile.private-counts.owner") {
            Endpoint.user(idOrSlug: "alice", includeBio: true)
        },
        ManifestRegisteredEndpoint(id: "native.users.vouch-context.default") {
            Endpoint.userTrustContext(userId: "user-abc")
        },
        ManifestRegisteredEndpoint(id: "native.users.profile.posts.all") {
            Endpoint.userPosts(
                userId: "user-abc",
                postTypes: "review,discussion,comment",
                timeRange: ApiFixtureLoader.optionalQueryValue("native.users.profile.posts.all", "time_range")
            )
        },
        ManifestRegisteredEndpoint(id: "native.users.profile.posts.reviews") {
            Endpoint.userPosts(
                userId: "user-abc",
                postTypes: "review",
                timeRange: ApiFixtureLoader.optionalQueryValue("native.users.profile.posts.reviews", "time_range")
            )
        },
        ManifestRegisteredEndpoint(id: "native.users.profile.posts.discussions") {
            Endpoint.userPosts(
                userId: "user-abc",
                postTypes: "discussion",
                timeRange: ApiFixtureLoader.optionalQueryValue("native.users.profile.posts.discussions", "time_range")
            )
        },
        ManifestRegisteredEndpoint(id: "native.users.profile.posts.comments") {
            Endpoint.userPosts(
                userId: "user-abc",
                postTypes: "comment",
                timeRange: ApiFixtureLoader.optionalQueryValue("native.users.profile.posts.comments", "time_range")
            )
        },
        ManifestRegisteredEndpoint(id: "native.users.profile.posts.staff-provenance") {
            Endpoint.userPosts(
                userId: "user-abc",
                postTypes: "discussion,review",
                timeRange: ApiFixtureLoader.optionalQueryValue(
                    "native.users.profile.posts.staff-provenance",
                    "time_range"
                )
            )
        },
        ManifestRegisteredEndpoint(id: "native.users.profile.topics-following.first-page") {
            Endpoint.userTopicsFollowing(userId: "user-abc")
        },
        ManifestRegisteredEndpoint(id: "native.users.profile.topics-following.next-page") {
            Endpoint.userTopicsFollowing(
                userId: "user-abc",
                after: "eyJ0aW1lc3RhbXAiOjE3ODI5MjE2MDAwMDAwMDAsImlkIjoiMDAwMDAwMDAtMDAwMC03MDAwLTgwMDAtMDAwMDAwMDAwMDAxIn0"
            )
        },
        ManifestRegisteredEndpoint(id: "native.users.profile.sources-following.article") {
            Endpoint.userRssFeeds(userId: "user-abc", feedType: "article", limit: 25)
        },
        ManifestRegisteredEndpoint(id: "native.users.profile.communities-member.first-page") {
            Endpoint.userCommunitiesMember(userId: "user-abc")
        },
        ManifestRegisteredEndpoint(id: "native.users.profile.communities-member.next-page") {
            Endpoint.userCommunitiesMember(
                userId: "user-abc",
                after: "eyJpZCI6IjAwMDAwMDAwLTAwMDAtNzAwMC04MDAwLTAwMDAwMDAwMDAwMiJ9"
            )
        },
        ManifestRegisteredEndpoint(id: "native.hostnames.default") {
            Endpoint.hostnames(query: "example")
        },
        ManifestRegisteredEndpoint(id: "native.hostname.default") {
            Endpoint.hostname(idOrHostname: "hostname-1")
        },
        ManifestRegisteredEndpoint(id: "native.urls.default") {
            Endpoint.urls(query: "example")
        },
        ManifestRegisteredEndpoint(id: "native.url.default") {
            Endpoint.url(urlId: "url-1")
        },
        ManifestRegisteredEndpoint(id: "native.url-crawls.default") {
            Endpoint.urlCrawls(urlId: "url-1")
        },
        ManifestRegisteredEndpoint(id: "native.paid.url-crawls.default") {
            Endpoint.urlCrawls(urlId: "url-1")
        },
        ManifestRegisteredEndpoint(id: "web.paid.rss-feed-crawls.default") {
            Endpoint.rssFeedCrawls(id: "rss-feed-1")
        },
        ManifestRegisteredEndpoint(id: "web.paid.rss-feed-crawl.default") {
            Endpoint.rssFeedCrawl(id: "rss-feed-1", crawlId: "crawl-1")
        },
        ManifestRegisteredEndpoint(id: "web.admin.rss-feed-crawl.default") {
            Endpoint.rssFeedCrawl(id: "rss-feed-1", crawlId: "crawl-1")
        },
        ManifestRegisteredEndpoint(id: "native.paid.url-crawl.default") {
            Endpoint.urlCrawl(urlId: "url-1", crawlId: "crawl-1")
        },
        ManifestRegisteredEndpoint(id: "native.url-crawl.default") {
            Endpoint.urlCrawl(urlId: "url-1", crawlId: "crawl-1")
        },
        ManifestRegisteredEndpoint(id: "native.url-crawl-trigger.default") {
            Endpoint.triggerUrlCrawl(urlId: "url-1")
        }
    ]
}
