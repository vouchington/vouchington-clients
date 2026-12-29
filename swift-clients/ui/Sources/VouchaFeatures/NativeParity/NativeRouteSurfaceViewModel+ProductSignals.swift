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
            event: ProductEvent(page: .landingPage, id: page.id),
            client: client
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

    func recordRssFeedView(feedId: String, client: APIClient) {
        recordProductSignalOnce(
            "rss-feed-view:\(feedId)",
            event: ProductEvent(page: .rssFeed, id: feedId),
            client: client
        )
    }

    func recordProductSignalOnce(_ key: String, event: ProductEvent?, client: APIClient) {
        guard recordedProductSignalKeys.insert(key).inserted else { return }
        dispatchProductSignal(event, client: client)
    }

    func recordPublicLandingItemClick(
        landingPageId: String,
        itemId: String,
        groupMemberId: String? = nil
    ) {
        guard let client else { return }
        dispatchProductSignal(
            ProductEvent(landingPageId: landingPageId, itemId: itemId, groupMemberId: groupMemberId), client: client
        )
    }

    private func dispatchProductSignal(_ event: ProductEvent?, client: APIClient) {
        guard let event, isSignedIn, productSignalsActive, let epoch = productSessionEpoch,
              epoch == client.sessionEpoch, !client.globalPrivacyControlEnabled,
              pendingProductEvents.count < 100 else { return }
        pendingProductEvents.append(event)
        guard productSignalTask == nil else { return }
        productSignalTask = Task {
            defer {
                productSignalTask = nil
                pendingProductEvents.removeAll()
            }
            while !pendingProductEvents.isEmpty {
                // Coalesce interactions without delaying navigation or extending the window on every click.
                do { try await Task.sleep(for: .milliseconds(50)) } catch { return }
                guard productSignalsActive, !Task.isCancelled, !client.globalPrivacyControlEnabled,
                      epoch == client.sessionEpoch else { return }
                let batch = pendingProductEvents
                pendingProductEvents.removeAll()
                await sendEvents(batch, client: client, epoch: epoch)
            }
        }
    }

    private func sendEvents(_ events: [ProductEvent], client: APIClient, epoch: UInt64) async {
        await withTaskGroup(of: Void.self) { group in
            group.addTask {
                let _: EmptyResponse? = try? await client.send(.productEvents(events), expectedSessionEpoch: epoch)
            }
            group.addTask { try? await Task.sleep(for: .seconds(5)) }
            _ = await group.next()
            group.cancelAll()
        }
    }

    func beginProductSurfaceActivation() {
        guard !productSurfaceVisible, productSignalsActive else { return }
        productSurfaceVisible = true
        recordedProductSignalKeys.removeAll()
        if let page = publicLandingPage, let client {
            recordProductSignalOnce(
                "landing-visit:\(page.id)",
                event: ProductEvent(page: .landingPage, id: page.id),
                client: client
            )
        }
    }

    func endProductSurfaceActivation() {
        productSurfaceVisible = false
    }

    func invalidateProductSignals() {
        productSignalsActive = false
        productSignalTask?.cancel()
        pendingProductEvents.removeAll()
        publicLandingPage = nil
    }

}
