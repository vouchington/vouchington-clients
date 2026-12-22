import Foundation
import VouchaAPI
import VouchaCore
import VouchaModels

public extension LandingPagesViewModel {
    var isAnalyticsPaidAccessRequired: Bool {
        selectedPage != nil && !canViewAnalytics
    }

    func loadSelectedPageAnalytics() async {
        analyticsLoadGeneration += 1
        let requestGeneration = analyticsLoadGeneration
        guard let client, let pageId = selectedPage?.id else {
            resetSelectedPageAnalytics()
            return
        }
        guard await refreshAnalyticsEntitlement(
            client: client,
            pageId: pageId,
            requestGeneration: requestGeneration
        ) else {
            // A newer load owns the state, including its pending refresh.
            if analyticsLoadGeneration == requestGeneration { resetSelectedPageAnalytics() }
            return
        }

        let requestedPageId = pageId
        resetSelectedPageAnalytics()
        selectedPageAnalyticsState = .loading
        do {
            let response: LandingPageAnalyticsResponse = try await client.send(.myLandingPageAnalytics(pageId: pageId))
            guard selectedPage?.id == requestedPageId, analyticsLoadGeneration == requestGeneration else { return }
            selectedPageAnalytics = response.analytics
            selectedPageAnalyticsState = .loaded
            if response.analytics.isPending { analyticsPollRequest = requestGeneration }
        } catch {
            guard selectedPage?.id == requestedPageId, analyticsLoadGeneration == requestGeneration else { return }
            selectedPageAnalyticsState = analyticsFailureState(error)
        }
    }

    /// Refetches pending analytics until they are ready. Cancelling the task stops it.
    func pollPendingAnalytics() async {
        guard let client, let request = analyticsPollRequest, let pageId = selectedPage?.id else { return }
        let outcome = await analyticsPolling.run {
            do {
                let response: LandingPageAnalyticsResponse = try await client.send(
                    .myLandingPageAnalytics(pageId: pageId)
                )
                guard !Task.isCancelled, ownsAnalyticsPoll(request, pageId: pageId) else { return false }
                selectedPageAnalytics = response.analytics
                return response.analytics.isPending
            } catch {
                guard !Task.isCancelled, ownsAnalyticsPoll(request, pageId: pageId) else { return false }
                selectedPageAnalyticsState = analyticsFailureState(error)
                return false
            }
        }
        guard outcome != .cancelled, ownsAnalyticsPoll(request, pageId: pageId) else { return }
        isAnalyticsStillComputing = outcome == .gaveUp
        analyticsPollRequest = nil
    }

    func reloadSelectedPageAnalytics() async {
        await loadSelectedPageAnalytics()
    }

    func clearSelectedPageAnalytics() {
        analyticsLoadGeneration += 1
        resetSelectedPageAnalytics()
    }

    private func resetSelectedPageAnalytics() {
        selectedPageAnalytics = nil
        selectedPageAnalyticsState = .idle
        analyticsPollRequest = nil
        isAnalyticsStillComputing = false
    }

    private func ownsAnalyticsPoll(_ request: Int, pageId: String) -> Bool {
        analyticsPollRequest == request && analyticsLoadGeneration == request && selectedPage?.id == pageId
    }

    private func analyticsFailureState(_ error: any Error) -> LoadState {
        .error(error as? VouchaError ?? .unexpected(error.localizedDescription))
    }

    private func refreshAnalyticsEntitlement(
        client: APIClient,
        pageId: String,
        requestGeneration: Int
    ) async -> Bool {
        guard requiresAuthoritativeAnalyticsMembership else { return canViewAnalytics }
        do {
            let response: MembershipResponse = try await client.send(.membershipMe)
            guard selectedPage?.id == pageId, analyticsLoadGeneration == requestGeneration else { return false }
            canViewAnalytics = response.membership.map(hasActivePlusOrProMembership) ?? false
            return canViewAnalytics
        } catch {
            guard selectedPage?.id == pageId, analyticsLoadGeneration == requestGeneration else { return false }
            canViewAnalytics = false
            return false
        }
    }

    private func hasActivePlusOrProMembership(_ membership: Membership) -> Bool {
        guard membership.status == .active || membership.status == .pastDue,
              membership.expiresAt.map({ $0 > now() }) ?? true else { return false }
        return ["plus", "pro"].contains(membership.plan.lowercased())
    }
}
