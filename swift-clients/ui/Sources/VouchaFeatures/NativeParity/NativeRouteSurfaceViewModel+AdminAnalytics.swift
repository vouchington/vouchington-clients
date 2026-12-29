import Foundation
import VouchaAPI
import VouchaCore
import VouchaLocalization

struct NativeAdminAnalytics {
    let id = UUID()
    var epoch: UInt64?
    var pending: [NativeAdminAnalyticsTarget] = []
    var rowIDs: Set<String> = []
}

struct NativeAdminAnalyticsTarget {
    let username: String
    let pageID: String
    let slug: String
    let summary: LandingPageSummary?
    let rowID = UUID().uuidString

    enum Result {
        case response(AdminLandingPageAnalyticsResponse)
        case unavailable, denied
    }

    func fetch(client: APIClient, epoch: UInt64) async -> Result {
        guard !Task.isCancelled else { return .unavailable }
        do {
            let response: AdminLandingPageAnalyticsResponse = try await client.send(
                .adminLandingPageAnalytics(username: username, slug: slug),
                expectedSessionEpoch: epoch
            )
            guard response.landingPage.id == pageID else { return .unavailable }
            return .response(response)
        } catch let error as VouchaError where error.apiStatusCode == 403 || error.apiStatusCode == 401 {
            return .denied
        } catch {
            return .unavailable
        }
    }
}

extension NativeRouteSurfaceViewModel {
    var adminAnalyticsPollID: UUID? {
        guard case .loaded = state, !adminAnalytics.pending.isEmpty else { return nil }
        return adminAnalytics.id
    }

    func clearAdminAnalytics() {
        if !adminAnalytics.rowIDs.isEmpty {
            rows.removeAll { adminAnalytics.rowIDs.contains($0.id) }
        }
        adminAnalytics = NativeAdminAnalytics()
    }

    func adminLandingPageAnalyticsRows(
        client: APIClient, targets: [NativeAdminAnalyticsTarget], heading: NativeRouteDestinationRow? = nil
    ) async -> [NativeRouteDestinationRow] {
        let id = adminAnalytics.id
        adminAnalytics.epoch = client.sessionEpoch
        var result = [heading].compactMap { $0 }
        await fetchAnalytics(client: client, targets: targets, id: id) { target, response in
            if let response, response.analytics.isPending { adminAnalytics.pending.append(target) }
            result += adminRows(target, response: response)
        }
        guard ownsAnalytics(id, client: client) else { return [] }
        adminAnalytics.rowIDs = Set(result.map(\.id))
        return result
    }

    func pollAdminAnalytics() async {
        guard let id = adminAnalyticsPollID, let client else { return }
        let outcome = await analyticsPolling.run {
            guard ownsAnalytics(id, client: client) else { return false }
            await fetchAnalytics(client: client, targets: adminAnalytics.pending, id: id) { target, response in
                guard response?.analytics.isPending != true else { return }
                adminAnalytics.pending.removeAll { $0.rowID == target.rowID }
                guard let index = rows.firstIndex(where: { $0.id == target.rowID }) else { return }
                let replacement = adminRows(target, response: response)
                adminAnalytics.rowIDs.formUnion(replacement.map(\.id))
                rows.replaceSubrange(index ... index, with: replacement)
            }
            return ownsAnalytics(id, client: client) && !adminAnalytics.pending.isEmpty
        }
        guard outcome == .gaveUp, ownsAnalytics(id, client: client) else { return }
        for target in adminAnalytics.pending {
            guard let index = rows.firstIndex(where: { $0.id == target.rowID }) else { continue }
            rows[index] = computingAnalyticsRow(rows[index].titleText, .nativeLandingPagesAnalyticsStillComputing)
            adminAnalytics.rowIDs.insert(rows[index].id)
        }
        adminAnalytics.pending = []
    }

    private func ownsAnalytics(_ id: UUID, client: APIClient) -> Bool {
        !Task.isCancelled && isAdministrator && productSignalsActive && adminAnalytics.id == id &&
            adminAnalytics.epoch == client.sessionEpoch
    }

    private func fetchAnalytics(
        client: APIClient, targets: [NativeAdminAnalyticsTarget], id: UUID,
        receive: (NativeAdminAnalyticsTarget, AdminLandingPageAnalyticsResponse?) -> Void
    ) async {
        guard let epoch = adminAnalytics.epoch else { return }
        for start in stride(from: 0, to: targets.count, by: 4) {
            guard ownsAnalytics(id, client: client) else { return }
            let batch = targets[start ..< min(start + 4, targets.count)]
            let fetched = await withTaskGroup(of: (Int, NativeAdminAnalyticsTarget.Result).self) { group in
                for index in batch.indices {
                    group.addTask { await (index, batch[index].fetch(client: client, epoch: epoch)) }
                }
                var results: [Int: NativeAdminAnalyticsTarget.Result] = [:]
                for await (index, result) in group {
                    results[index] = result
                }
                return results
            }
            guard ownsAnalytics(id, client: client) else { return }
            for index in batch.indices {
                switch fetched[index] {
                case let .response(response): receive(batch[index], response)
                case .denied:
                    clearAdminAnalytics()
                    return
                case .unavailable, nil: receive(batch[index], nil)
                }
            }
        }
    }

    private func adminRows(
        _ target: NativeAdminAnalyticsTarget, response: AdminLandingPageAnalyticsResponse?
    ) -> [NativeRouteDestinationRow] {
        if let summary = target.summary {
            let detail: UiVerbatimText = if response?.analytics.isPending == true {
                .message(.sharedLandingPageAnalyticsComputing)
            } else if let analytics = response?.analytics {
                .joined([
                    .count(analytics.totalVisits, item: "visit"),
                    .count(analytics.totalClicks, item: "click"),
                    .count(analytics.conversionFunnel.totalSignups, item: "signup")
                ])
            } else {
                .joined([summary.slug, summary.subtitle].compactMap { $0 }.map(UiVerbatimText.userContent))
            }
            return [.init(
                id: target.rowID, icon: "chart.bar.xaxis",
                title: .userContent(response?.landingPage.title ?? summary.title), detail: detail
            )]
        }
        guard let analytics = response?.analytics else { return [] }
        guard analytics.isPending else { return landingPageAnalyticsRows(analytics) }
        return [.init(
            id: target.rowID, icon: "hourglass", title: appText(.nativeSwiftNavigationTitlesAnalytics),
            detail: .message(.sharedLandingPageAnalyticsComputing)
        )]
    }
}
