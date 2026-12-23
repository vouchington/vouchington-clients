import Foundation
import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

extension CommunityDetailViewModel {
    func loadModerationRows(
        client: APIClient,
        tab: CommunitySurfaceTab,
        revision: Int
    ) async throws -> [NativeRouteDestinationRow] {
        async let pendingPosts: NativeCommunityPostsResponse = client.send(
            .communityPendingPosts(idOrSlug: slug, limit: 10)
        )
        async let pendingReports: CommunityPendingReportsResponse = client.send(
            .communityPendingReports(idOrSlug: slug)
        )
        async let moderatorStats = loadModeratorStatsIfAvailable(client: client)
        let posts = try await pendingPosts
        let reports = try await pendingReports
        let stats = try await moderatorStats
        guard isCurrentCommunityLoad(revision, tab: tab) else { throw CancellationError() }
        pendingReportPagination.reset(items: reports.reports)
        pendingReportPagination.restoreContinuation(
            endCursor: reports.pageInfo.endCursor,
            hasMore: reports.pageInfo.hasNextPage
        )
        return moderatorStatRows(stats, client: client) + [
            pendingPostsRow(count: posts.results.count),
            .init(
                icon: "exclamationmark.triangle",
                title: UiMessage(.nativeSwiftCommunitiesPendingReports),
                detail: UiMessage(
                    .nativeSwiftCommunitiesQueuedCount,
                    numberParameters: ["count": Double(reports.reports.count)]
                )
            )
        ]
    }

    private func moderatorStatRows(
        _ response: CommunityModeratorStatsResponse?,
        client: APIClient
    ) -> [NativeRouteDestinationRow] {
        let imageConfig = AppConfig(baseURL: client.baseURL, imageBaseURL: client.imageBaseURL)
        return (response?.stats ?? []).map { stat in
            let user = response?.users[stat.actorUserId]
            return NativeRouteDestinationRow(
                id: stat.actorUserId,
                icon: "person",
                avatarURL: imageConfig.imageURL(for: user?.profileImagePlacement, width: 96),
                title: AccountNamePresentation.label(user?.verifiedDisplayName, user?.username),
                detail: .message(.nativeSwiftRouteSurfaceNumberValue, numberParameters: ["value": Double(stat.total)])
            )
        }
    }

    private func pendingPostsRow(count: Int) -> NativeRouteDestinationRow {
        .init(
            icon: "checklist",
            title: UiMessage(.nativeSwiftCommunitiesPendingPosts),
            detail: UiMessage(.nativeSwiftCommunitiesQueuedCount, numberParameters: ["count": Double(count)])
        )
    }

    /// A review in the Pending posts list changes the pending-post count, the moderator
    /// statistics and any moderation results on screen. Only those are refreshed, so loaded
    /// pages of reports stay.
    func pendingPostReviewed(_ status: UiMessage) async {
        statusMessage = status
        discardModerationResults()
        guard selectedTab == .moderation, let client else { return }
        pendingPostReviewRevision += 1
        let reviewRevision = pendingPostReviewRevision
        let loadRevision = communityLoadRevision
        var isCurrent: Bool {
            reviewRevision == pendingPostReviewRevision && isCurrentCommunityLoad(loadRevision, tab: .moderation)
        }
        do {
            async let pendingPosts: NativeCommunityPostsResponse = client.send(
                .communityPendingPosts(idOrSlug: slug, limit: 10)
            )
            async let moderatorStats = loadModeratorStatsIfAvailable(client: client)
            let posts = try await pendingPosts
            let stats = try await moderatorStats
            guard isCurrent else { return }
            let otherRows = summary.rows.filter { $0.icon != "person" && $0.icon != "checklist" }
            summary.rows = moderatorStatRows(stats, client: client)
                + [pendingPostsRow(count: posts.results.count)]
                + otherRows
        } catch {
            guard isCurrent else { return }
            state = .error(UiMessage(.nativeSwiftCommunityStatusUnableToLoadCommunity))
        }
    }

    private func loadModeratorStatsIfAvailable(client: APIClient) async throws -> CommunityModeratorStatsResponse? {
        do {
            return try await client.send(.communityModeratorStats(idOrSlug: slug))
        } catch let error as VouchaError {
            switch error {
            case .forbidden, .notFound,
                 .api(statusCode: 403, _), .api(statusCode: 404, _),
                 .apiMessage(statusCode: 403, _, _), .apiMessage(statusCode: 404, _, _):
                return nil
            default:
                throw error
            }
        }
    }

    func loadMorePendingReports() async {
        guard selectedTab == .moderation, let client,
              let request = pendingReportPagination.beginNextPage() else { return }
        do {
            let response: CommunityPendingReportsResponse = try await client.send(
                .communityPendingReports(idOrSlug: slug, after: request.cursor)
            )
            guard selectedTab == .moderation else {
                pendingReportPagination.cancel(request)
                return
            }
            guard pendingReportPagination.complete(
                request,
                items: response.reports,
                endCursor: response.pageInfo.endCursor,
                hasNextPage: response.pageInfo.hasNextPage
            ) else { return }
            replacePendingReportCount()
        } catch is CancellationError {
            pendingReportPagination.cancel(request)
        } catch let error as VouchaError {
            if Task.isCancelled {
                pendingReportPagination.cancel(request)
                return
            }
            pendingReportPagination.fail(request, error: error)
        } catch {
            if Task.isCancelled {
                pendingReportPagination.cancel(request)
                return
            }
            pendingReportPagination.fail(request, error: .unexpected(error.localizedDescription))
        }
    }

    private func replacePendingReportCount() {
        guard let index = summary.rows.firstIndex(where: { $0.icon == "exclamationmark.triangle" }) else { return }
        summary.rows[index] = .init(
            icon: "exclamationmark.triangle",
            title: UiMessage(.nativeSwiftCommunitiesPendingReports),
            detail: UiMessage(
                .nativeSwiftCommunitiesQueuedCount,
                numberParameters: ["count": Double(pendingReportPagination.items.count)]
            )
        )
    }
}
