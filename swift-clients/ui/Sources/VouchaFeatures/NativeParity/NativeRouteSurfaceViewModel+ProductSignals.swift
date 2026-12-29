import Foundation
import VouchaAPI

extension NativeRouteSurfaceViewModel {
    func loadPublicLandingRows(
        client: APIClient,
        endpoint: Endpoint
    ) async throws -> [NativeRouteDestinationRow] {
        let response: NativePublicLandingPageResponse = try await client.send(endpoint)
        guard productSignalsActive else { return [] }
        let page = response.landingPage
        publicLandingPage = page
        recordProductSignalOnce(
            "landing-visit:\(page.id)",
            event: ProductEvent(page: .landingPage, id: page.id)
        )
        var rows = [
            row(
                "doc.text",
                rawText(page.title),
                .joined([
                    rawText(page.slug),
                    page.isDefault ? appText(.nativeSwiftCommunityRowsDefaultValue) : nil,
                    page.subtitle.map(rawText)
                ].compactMap { $0 })
            )
        ]
        if isAdministrator, let username = response.user.username {
            if let analytics: AdminLandingPageAnalyticsResponse = try? await client.send(
                .adminLandingPageAnalytics(username: username, slug: page.slug)
            ) {
                // This inline admin block does not poll, so it asks for a reload.
                rows.append(contentsOf: analytics.analytics.isPending
                    ? [computingAnalyticsRow(
                        appText(.nativeSwiftNavigationTitlesAnalytics),
                        .nativeLandingPagesAnalyticsStillComputing
                    )]
                    : landingPageAnalyticsRows(analytics.analytics))
            }
        }
        return rows
    }

    func recordRssFeedView(feedId: String) {
        recordProductSignalOnce(
            "rss-feed-view:\(feedId)",
            event: ProductEvent(page: .rssFeed, id: feedId)
        )
    }

    func recordProductSignalOnce(_ key: String, event: ProductEvent?) {
        guard recordedProductSignalKeys.insert(key).inserted else { return }
        productQueue.enqueue(event)
    }

    func recordPublicLandingItemClick(
        landingPageId: String,
        itemId: String,
        groupMemberId: String? = nil
    ) {
        productQueue.enqueue(
            ProductEvent(landingPageId: landingPageId, itemId: itemId, groupMemberId: groupMemberId)
        )
    }

    func beginProductSurfaceActivation() {
        guard !productSurfaceVisible, productSignalsActive else { return }
        productSurfaceVisible = true
        recordedProductSignalKeys.removeAll()
        if let page = publicLandingPage {
            recordProductSignalOnce(
                "landing-visit:\(page.id)",
                event: ProductEvent(page: .landingPage, id: page.id)
            )
        }
    }

    func endProductSurfaceActivation() {
        productSurfaceVisible = false
    }

    func invalidateProductSignals() {
        productSignalsActive = false
        productQueue.invalidate()
        publicLandingPage = nil
    }

}
