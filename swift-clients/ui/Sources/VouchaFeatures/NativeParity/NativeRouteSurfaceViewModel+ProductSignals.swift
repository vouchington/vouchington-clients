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
        publicLandingResponse = response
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
            let target = NativeAdminAnalyticsTarget(
                username: username, pageID: page.id, slug: page.slug, summary: nil
            )
            await rows.append(contentsOf: adminLandingPageAnalyticsRows(client: client, targets: [target]))
        }
        return rows
    }

    func recordLoadedEntityVisit() {
        if destination == .userProfile, userProfile.scope == .overview {
            recordEntityVisit(.user, id: userProfile.header?.user.id)
        } else if destination == .sourceDetail {
            recordEntityVisit(.topic, id: topicPostCollection == nil ? sourceVisitTopicId : topicDetailId)
        } else if destination == .topicDetail, routeMatch?.path.hasPrefix("/instance/") != true {
            recordEntityVisit(.topic, id: topicDetailId)
        }
    }

    func recordEntityVisit(_ page: ProductEvent.Page, id: String?) {
        guard !Task.isCancelled, let id, let event = ProductEvent(page: page, id: id) else { return }
        recordProductSignalOnce("entity:\(page.rawValue):\(id)", event: event)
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
        if case .loaded = state { recordLoadedEntityVisit() }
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
        clearAdminAnalytics()
        productQueue.invalidate()
        publicLandingResponse = nil
    }

}
