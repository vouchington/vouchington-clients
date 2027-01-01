import Foundation
import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

extension NativeRouteSurfaceViewModel {
    func loadUserProfileRows(client: APIClient) async throws -> [NativeRouteDestinationRow] {
        guard let match = routeMatch, let scope = NativeUserProfileScope(match: match) else {
            throw VouchaError.api(statusCode: 404, preconditionCode: nil)
        }
        let epoch = client.sessionEpoch
        let profile: UserProfileResponse = try await client.send(.user(
            idOrSlug: routeEntityId,
            includeBio: true
        ))
        if scope == .shares {
            guard epoch == client.sessionEpoch else { throw VouchaError.sessionExpired }
            userProfile.shareEpoch = epoch
            userProfile.withdrawalFailed = false
            userProfile.withdrawnShares = []
        }
        userProfile.scope = scope
        userProfile.header = profile
        if scope == .shares, !profile.userMetrics.permitsList("shares") { throw VouchaError.notFound }
        await configureProfileRelations(profile: profile, client: client)

        if scope == .overview {
            userProfile.pagination.reset()
            return await overviewRows(profile: profile, client: client)
        }
        let page = try await loadUserProfileCollection(
            scope: scope,
            userId: profile.user.id,
            after: nil,
            client: client
        )
        profileHackerNewsReferences = page.hackerNewsReferences
        userProfile.collection = page.collection
        userProfile.pagination.replaceItems(page.collection.paginationItems)
        userProfile.pagination.restoreContinuation(
            endCursor: page.pageInfo.endCursor,
            hasMore: page.pageInfo.hasNextPage
        )
        return []
    }

    private func configureProfileRelations(profile: UserProfileResponse, client: APIClient) async {
        let user = profile.user
        detailRelationEntityType = "user"
        detailRelationEntityId = user.id
        detailReportTarget = .user(id: user.id)
        async let identityResponse: NativeIdentityResponse = client.send(.myIdentity)
        let bookmarks: EntityBookmarksResponse? = try? await client.send(.bookmarks(
            entityType: "user",
            entityId: user.id
        ))
        let identity = try? await identityResponse
        guard detailRelationEntityId == user.id else { return }
        detailRelationBookmarks = bookmarks?.bookmarks ?? [:]
        detailRelationIsSelfProfile = user.id == identity?.identity.id
        if detailRelationIsSelfProfile {
            detailReportTarget = nil
        } else if identity != nil {
            try? await loadUserTags(client: client)
            userProfile.trustContext = try? await client.send(.userTrustContext(userId: user.id))
            userProfile.trustChoice = userProfile.trustContext?.electionVote?.choice
        }
    }

    private func overviewRows(
        profile: UserProfileResponse,
        client: APIClient
    ) async -> [NativeRouteDestinationRow] {
        var result = profile.profileLinks.compactMap { link -> NativeRouteDestinationRow? in
            guard let url = link.url.flatMap(URL.init(string:)) else { return nil }
            return .init(
                icon: "link",
                title: (link.name ?? link.handle ?? url.host).map(rawText)
                    ?? appText(.nativeSwiftLandingPagesProfileLink),
                detail: rawText(url.absoluteString),
                externalURL: url
            )
        }
        guard isAdministrator,
              let landingPages: LandingPageListResponse = try? await client.send(
                  .adminUserLandingPages(userId: profile.user.id)
              )
        else { return result }
        let heading = row(
            "chart.line.uptrend.xyaxis",
            appText(.nativeSwiftNavigationTitlesAnalytics),
            countText(landingPages.results.count, item: "page")
        )
        let targets = landingPages.results.compactMap { page in
            profile.user.username.map { NativeAdminAnalyticsTarget(
                username: $0, pageID: page.id, slug: page.slug, summary: page
            ) }
        }
        await result.append(contentsOf: adminLandingPageAnalyticsRows(
            client: client,
            targets: targets,
            heading: heading
        ))
        return result
    }
}
