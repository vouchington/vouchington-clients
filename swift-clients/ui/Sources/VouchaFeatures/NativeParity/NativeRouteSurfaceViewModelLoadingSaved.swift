import Foundation
import VouchaAPI
import VouchaCore

extension NativeRouteSurfaceViewModel {
    func loadBookmarkRows(client: APIClient) async throws -> [NativeRouteDestinationRow] {
        let identity: NativeIdentityResponse = try await client.send(.myIdentity)
        let userId = identity.identity.id
        if let collection = bookmarkCollection(for: userId) {
            currentBookmarkCollection = collection
            try await loadInitialBookmarkPage(collection: collection, client: client)
            return []
        }

        async let postsResponse: NativeListResponse = client.nativeSavedSummary(userId: userId, entity: .posts)
        async let feedItemsResponse: NativeListResponse = client.nativeSavedSummary(
            userId: userId,
            entity: .rssFeedItems
        )
        async let urlsResponse: NativeListResponse = client.nativeSavedSummary(userId: userId, entity: .urls)
        async let communitiesResponse: NativeListResponse = client.nativeSavedSummary(
            userId: userId,
            entity: .communities
        )

        let posts = try await postsResponse
        let feedItems = try await feedItemsResponse
        let urls = try await urlsResponse
        let communities = try await communitiesResponse

        return [
            row("doc.text", appText(.nativeSwiftRouteSurfaceSavedPosts), countText(posts.results.count, item: "item")),
            row(
                "headphones",
                appText(.nativeSwiftRouteSurfaceSavedFeedItems),
                countText(feedItems.results.count, item: "item")
            ),
            row("link", appText(.nativeSwiftRouteSurfaceSavedUrls), countText(urls.results.count, item: "item")),
            row(
                "person.3",
                appText(.nativeSwiftRouteSurfaceSavedCommunities),
                countText(communities.results.count, item: "item")
            )
        ]
    }

    func loadLandingPageRows(client: APIClient) async throws -> [NativeRouteDestinationRow] {
        if let publicLandingEndpoint {
            return try await loadPublicLandingRows(client: client, endpoint: publicLandingEndpoint)
        }
        if let slug = routeMatch?.param("slug") {
            return try await loadMyLandingPageRows(client: client, slug: slug)
        }

        let pages: NativeLandingPagesResponse = try await client.send(.myLandingPages)
        let candidates: NativeLandingPageCandidatesResponse = try await client.send(.myLandingPageCandidates)

        var rows = pages.results.map {
            row(
                "doc.text",
                rawText($0.title),
                .joined([
                    rawText($0.slug),
                    $0.isDefault ? appText(.nativeSwiftCommunityRowsDefaultValue) : nil,
                    $0.subtitle.map(rawText)
                ].compactMap { $0 })
            )
        }

        let candidateDetail = [
            nativeListItemDetail(candidates.candidates.profileLinks, item: "link"),
            nativeListItemDetail(candidates.candidates.reviews, item: "review"),
            nativeListItemDetail(candidates.candidates.referralLinks, item: "link")
        ]
        rows.append(row(
            "sparkles",
            appText(.nativeSwiftRouteSurfaceLandingPageCandidates),
            .joined(candidateDetail)
        ))

        return rows
    }

    private func loadMyLandingPageRows(client: APIClient, slug: String) async throws -> [NativeRouteDestinationRow] {
        let pages: NativeLandingPagesResponse = try await client.send(.myLandingPages)
        guard let page = pages.results.first(where: { page in
            if let landingAnalyticsPageId { return page.id == landingAnalyticsPageId }
            return page.slug == slug
        }) else {
            return [row(
                "doc.text",
                appText(.nativeSwiftRouteSurfaceLandingPage),
                appText(.nativeSwiftRouteSurfaceNoPageFound, parameters: ["slug": slug])
            )]
        }

        if routeMatch?.template == "/my/landing-page/:slug/analytics" {
            landingAnalyticsPageId = page.id
            do {
                let response: LandingPageAnalyticsResponse = try await client.send(
                    .myLandingPageAnalytics(pageId: page.id)
                )
                return ownerLandingAnalyticsRows(response.analytics, pageId: page.id, title: page.title)
            } catch let error as VouchaError where error.apiStatusCode == 403 {
                landingAnalyticsRequiresPlan = true
                return []
            }
        }

        let response: NativeMyLandingPageResponse = try await client.send(.myLandingPage(id: page.id))
        return [
            row(
                "doc.text",
                rawText(response.landingPage.title),
                rawText(response.landingPage.slug)
            ),
            row(
                "list.bullet",
                appText(.nativeSwiftRouteSurfaceItems),
                nativeListItemDetail(response.landingPage.items, item: "item")
            )
        ]
    }

    private var publicLandingEndpoint: Endpoint? {
        guard let routeMatch, routeMatch.path.hasPrefix("/my/") == false else { return nil }
        guard let username = routeMatch.param("username") ?? routeMatch.param("idOrUsername") ?? routeMatch.param("id")
        else {
            return nil
        }
        if let slug = routeMatch.param("slug") {
            return .publicLandingPage(username: username, slug: slug)
        }
        return .publicDefaultLandingPage(username: username)
    }

    func landingPageAnalyticsRows(
        _ analytics: LandingPageAnalytics,
        title: String? = nil
    ) -> [NativeRouteDestinationRow] {
        [
            row(
                "chart.line.uptrend.xyaxis",
                title.map(rawText) ?? appText(.nativeSwiftRouteSurfaceVisits),
                countText(analytics.totalVisits, item: "visit")
            ),
            row(
                "cursorarrow.click",
                appText(.nativeSwiftRouteSurfaceClicks),
                countText(analytics.totalClicks, item: "click")
            ),
            row(
                "person.2",
                appText(.nativeSwiftRouteSurfaceUniqueVisitors),
                countText(analytics.uniqueVisitors, item: "visitor")
            ),
            row(
                "person.badge.plus",
                appText(.nativeSwiftRouteSurfaceSignups),
                countText(analytics.conversionFunnel.totalSignups, item: "signup")
            )
        ]
    }

}
