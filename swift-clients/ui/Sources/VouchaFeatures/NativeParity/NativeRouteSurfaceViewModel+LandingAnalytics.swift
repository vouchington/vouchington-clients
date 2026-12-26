import Foundation
import VouchaAPI
import VouchaCore
import VouchaLocalization

/// The owner analytics route's computation that is still pending.
struct NativePendingLandingAnalytics: Equatable {
    let id = UUID()
    let pageId: String
    let title: String
    var gaveUp = false

    /// The view polls while this is set.
    var pollID: UUID? {
        gaveUp ? nil : id
    }
}

extension NativeRouteSurfaceViewModel {
    func ownerLandingAnalyticsRows(
        _ analytics: LandingPageAnalytics,
        pageId: String,
        title: String
    ) -> [NativeRouteDestinationRow] {
        guard analytics.isPending else {
            pendingLandingAnalytics = nil
            return landingPageAnalyticsRows(analytics, title: title)
        }
        pendingLandingAnalytics = NativePendingLandingAnalytics(pageId: pageId, title: title)
        return [computingAnalyticsRow(rawText(title), .sharedLandingPageAnalyticsComputing)]
    }

    func computingAnalyticsRow(_ title: UiVerbatimText, _ status: UiMessageKey) -> NativeRouteDestinationRow {
        row("hourglass", title, appText(status))
    }

    /// Refetches the pending analytics route until it is ready. Cancelling the task stops it.
    func pollPendingLandingAnalytics() async {
        guard let client, let pending = pendingLandingAnalytics, !pending.gaveUp else { return }
        let outcome = await analyticsPolling.run {
            do {
                let response: LandingPageAnalyticsResponse = try await client.send(
                    .myLandingPageAnalytics(pageId: pending.pageId)
                )
                guard !Task.isCancelled, pendingLandingAnalytics?.id == pending.id else { return false }
                if response.analytics.isPending { return true }
                rows = landingPageAnalyticsRows(response.analytics, title: pending.title)
                pendingLandingAnalytics = nil
            } catch {
                guard !Task.isCancelled, pendingLandingAnalytics?.id == pending.id else { return false }
                let failure = error as? VouchaError ?? .api(statusCode: 0, preconditionCode: nil)
                if failure.apiStatusCode == 403 {
                    landingAnalyticsRequiresPlan = true
                    rows = []
                } else {
                    state = .error(failure)
                }
                pendingLandingAnalytics = nil
            }
            return false
        }
        guard outcome == .gaveUp, pendingLandingAnalytics?.id == pending.id else { return }
        pendingLandingAnalytics?.gaveUp = true
        rows = [computingAnalyticsRow(rawText(pending.title), .nativeLandingPagesAnalyticsStillComputing)]
    }

    /// Recheck access after viewing plans or restart a pending computation after polling stops.
    func reloadLandingAnalytics() async {
        if case .loading = state { return }
        state = .idle
        await load()
    }
}
