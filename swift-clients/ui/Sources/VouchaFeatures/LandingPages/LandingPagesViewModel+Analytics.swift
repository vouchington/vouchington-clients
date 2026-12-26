import Foundation
import VouchaAPI
import VouchaCore
import VouchaModels

public extension LandingPagesViewModel {
    var isAnalyticsPaidAccessRequired: Bool {
        guard selectedPage != nil, case let .error(error) = selectedPageAnalyticsState else { return false }
        return error.apiStatusCode == 403
    }

    func loadSelectedPageAnalytics() async {
        analyticsLoadGeneration += 1
        let requestGeneration = analyticsLoadGeneration
        guard let client, let pageId = selectedPage?.id else {
            resetSelectedPageAnalytics()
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
                if isAnalyticsPaidAccessRequired { selectedPageAnalytics = nil }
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
}
