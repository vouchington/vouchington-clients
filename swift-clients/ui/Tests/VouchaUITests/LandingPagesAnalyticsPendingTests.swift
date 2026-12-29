import Foundation
import Observation
import ViewInspector
@testable import VouchaAPI
@testable import VouchaFeatures
import XCTest

private let ownerPath = "/api/v1/my/landing-pages/page-1/analytics"

@MainActor
final class LandingPagesAnalyticsPendingTests: NativeRouteSurfaceViewModelTestCase {
    func testPollsPendingAnalyticsUntilTheyAreReady() async throws {
        CannedFeedURLProtocol.queuedHandlers[ownerPath] = [
            (pendingData(), 200, 0), (pendingData(signups: 3), 200, 0), (readyData(), 200, 0)
        ]
        let viewModel = try await loadedViewModel()
        XCTAssertNotNil(viewModel.analyticsPollRequest)

        await viewModel.pollPendingAnalytics()

        XCTAssertEqual(viewModel.selectedPageAnalytics?.totalVisits, 18)
        XCTAssertNil(viewModel.analyticsPollRequest)
        XCTAssertFalse(viewModel.isAnalyticsStillComputing)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(ownerPath), 3)
    }

    func testGivesUpAfterTheLastDelayAndAManualReloadStartsAgain() async throws {
        CannedFeedURLProtocol.handlers[ownerPath] = (pendingData(), 200)
        let viewModel = try await loadedViewModel()

        await viewModel.pollPendingAnalytics()

        XCTAssertTrue(viewModel.isAnalyticsStillComputing)
        XCTAssertNil(viewModel.analyticsPollRequest)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(ownerPath), 7)

        await viewModel.reloadSelectedPageAnalytics()

        XCTAssertFalse(viewModel.isAnalyticsStillComputing)
        XCTAssertNotNil(viewModel.analyticsPollRequest)
    }

    func testFailedRefetchKeepsTheLastResponseAndShowsTheError() async throws {
        CannedFeedURLProtocol.queuedHandlers[ownerPath] = [
            (pendingData(signups: 3), 200, 0), (Data("{}".utf8), 503, 0)
        ]
        let viewModel = try await loadedViewModel()

        await viewModel.pollPendingAnalytics()

        XCTAssertEqual(viewModel.selectedPageAnalytics?.conversionFunnel.totalSignups, 3)
        XCTAssertNil(viewModel.analyticsPollRequest)
        if case .error = viewModel.selectedPageAnalyticsState {} else {
            XCTFail("Expected the refetch error to show")
        }
    }

    func testLateResponseForAPreviousPageIsIgnored() async throws {
        CannedFeedURLProtocol.queuedHandlers[ownerPath] = [(pendingData(), 200, 0), (readyData(), 200, 0)]
        let viewModel = try await loadedViewModel()
        CannedFeedURLProtocol.suspendResponse(path: ownerPath)
        let poll = Task { await viewModel.pollPendingAnalytics() }
        let isSuspended = await CannedFeedURLProtocol.waitForSuspendedResponse(path: ownerPath)
        XCTAssertTrue(isSuspended)

        viewModel.setActivePage(makePage(id: "page-2"))
        CannedFeedURLProtocol.releaseNewestResponse(path: ownerPath)
        await poll.value

        XCTAssertNil(viewModel.selectedPageAnalytics)
        XCTAssertNil(viewModel.analyticsPollRequest)
    }

    func testForbiddenPollClearsPendingAnalytics() async throws {
        CannedFeedURLProtocol.queuedHandlers[ownerPath] = [(pendingData(), 200, 0), (Data("{}".utf8), 403, 0)]
        let viewModel = try await loadedViewModel()
        await viewModel.pollPendingAnalytics()

        XCTAssertTrue(viewModel.isAnalyticsPaidAccessRequired)
        XCTAssertNil(viewModel.selectedPageAnalytics)
        XCTAssertNil(viewModel.analyticsPollRequest)
    }

    func testOwnerRouteOffersPlansOnInitialAndPollingDenials() async throws {
        registerOwnerRoute()
        CannedFeedURLProtocol.queuedHandlers[ownerPath] = [
            (Data("{}".utf8), 403, 0), (pendingData(), 200, 0), (Data("{}".utf8), 403, 0), (readyData(), 200, 0)
        ]
        let viewModel = try routeViewModel()
        await viewModel.load()
        let surface = NativeListSurface(viewModel: viewModel)
        XCTAssertNoThrow(try surface.inspect().find(text: "Upgrade to Plus or Pro to view landing page analytics."))
        XCTAssertEqual(try surface.inspect().find(ViewType.NavigationLink.self).value(String.self), "/plans")

        await viewModel.reloadLandingAnalytics()
        XCTAssertNotNil(viewModel.pendingLandingAnalytics)
        await viewModel.pollPendingLandingAnalytics()
        XCTAssertTrue(viewModel.rows.isEmpty)
        XCTAssertEqual(try surface.inspect().find(ViewType.NavigationLink.self).value(String.self), "/plans")
        XCTAssertNil(viewModel.pendingLandingAnalytics)

        await viewModel.reloadLandingAnalytics()
        XCTAssertEqual(viewModel.rows.first?.detail, "18 visits")
        XCTAssertThrowsError(try surface.inspect().find(text: "View plans"))
    }

    func testRetryAfterViewingPlansUnlocksTheSameRouteWithoutAutomaticReloads() async throws {
        registerOwnerRoute()
        CannedFeedURLProtocol.queuedHandlers[ownerPath] = [(Data("{}".utf8), 403, 0), (readyData(), 200, 0)]
        let viewModel = try routeViewModel()
        let surface = NativeListSurface(viewModel: viewModel)
        await viewModel.load()
        XCTAssertEqual(try surface.inspect().find(ViewType.NavigationLink.self).value(String.self), "/plans")
        await viewModel.load()
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(ownerPath), 1)

        let retry = try surface.inspect().find(button: "Try Again")
        let refreshed = expectation(description: "Analytics rows refreshed")
        withObservationTracking { _ = viewModel.rows } onChange: { refreshed.fulfill() }
        try retry.tap()
        await fulfillment(of: [refreshed], timeout: 5)

        XCTAssertEqual(viewModel.rows.first?.detail, "18 visits")
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(ownerPath), 2)
        XCTAssertThrowsError(try surface.inspect().find(text: "View plans"))
        XCTAssertThrowsError(try surface.inspect().find(button: "Try Again"))
    }

    func testOwnerLinkLoadsBySelectedIdIfThePageWasRenamedBeforeOpening() async throws {
        registerOwnerRoute(slug: "renamed")
        CannedFeedURLProtocol.handlers[ownerPath] = (readyData(), 200)
        let model = try routeViewModel(selectedId: "page-1")
        await model.load()

        XCTAssertEqual(model.rows.first?.detail, "18 visits")
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(ownerPath), 1)
    }

    func testDeepLinkKeepsTheResolvedIdAcrossDenialAndRename() async throws {
        registerOwnerRoute()
        CannedFeedURLProtocol.queuedHandlers[ownerPath] = [(Data("{}".utf8), 403, 0), (readyData(), 200, 0)]
        let model = try routeViewModel()
        await model.load()
        XCTAssertTrue(model.landingAnalyticsRequiresPlan)

        registerOwnerRoute(slug: "renamed")
        await model.reloadLandingAnalytics()

        XCTAssertEqual(model.rows.first?.detail, "18 visits")
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(ownerPath), 2)
    }

    func testRetryNeverSubstitutesAnotherPageThatNowHasTheSlug() async throws {
        registerOwnerRoute()
        CannedFeedURLProtocol.handlers[ownerPath] = (Data("{}".utf8), 403)
        let model = try routeViewModel()
        await model.load()
        XCTAssertTrue(model.landingAnalyticsRequiresPlan)

        registerOwnerRoute(id: "page-2")
        await model.reloadLandingAnalytics()

        XCTAssertEqual(model.rows.first?.detail, "No page found for home")
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount("/api/v1/my/landing-pages/page-2/analytics"), 0)
    }

    func testOwnerListDenialDoesNotOfferAnalyticsPlans() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/my/landing-pages"] = (Data("{}".utf8), 403)
        let viewModel = try routeViewModel()
        await viewModel.load()

        XCTAssertFalse(viewModel.landingAnalyticsRequiresPlan)
        guard case let .error(error) = viewModel.state else { return XCTFail("Expected list access error") }
        XCTAssertEqual(error.apiStatusCode, 403)
    }

    func testLatePollDenialCannotReplaceReloadedRouteMetrics() async throws {
        registerOwnerRoute()
        CannedFeedURLProtocol.queuedHandlers[ownerPath] = [
            (pendingData(), 200, 0), (Data("{}".utf8), 403, 0), (readyData(), 200, 0)
        ]
        let viewModel = try routeViewModel()
        await viewModel.load()
        CannedFeedURLProtocol.suspendResponse(path: ownerPath)
        let poll = Task { await viewModel.pollPendingLandingAnalytics() }
        let polling = await CannedFeedURLProtocol.waitForSuspendedResponse(path: ownerPath)
        XCTAssertTrue(polling)
        let reload = Task { await viewModel.reloadLandingAnalytics() }
        let reloading = await CannedFeedURLProtocol.waitForSuspendedResponse(path: ownerPath, minimumCount: 2)
        XCTAssertTrue(reloading)
        CannedFeedURLProtocol.releaseNewestResponse(path: ownerPath)
        await reload.value
        CannedFeedURLProtocol.releaseResponse(path: ownerPath)
        await poll.value

        XCTAssertFalse(viewModel.landingAnalyticsRequiresPlan)
        XCTAssertEqual(viewModel.rows.first?.detail, "18 visits")
    }

    func testLateDenialKeepsTheNewerPendingLoad() async throws {
        CannedFeedURLProtocol.queuedHandlers[ownerPath] = [(Data("{}".utf8), 403, 0), (pendingData(signups: 3), 200, 0)]
        CannedFeedURLProtocol.suspendResponse(path: ownerPath)
        let viewModel = try LandingPagesViewModel(client: makeClient())
        viewModel.setActivePage(makePage(id: "page-1"))
        let older = Task { await viewModel.loadSelectedPageAnalytics() }
        let olderSuspended = await CannedFeedURLProtocol.waitForSuspendedResponse(path: ownerPath)
        XCTAssertTrue(olderSuspended)
        let newer = Task { await viewModel.reloadSelectedPageAnalytics() }
        let bothSuspended = await CannedFeedURLProtocol.waitForSuspendedResponse(path: ownerPath, minimumCount: 2)
        XCTAssertTrue(bothSuspended)

        CannedFeedURLProtocol.releaseNewestResponse(path: ownerPath)
        await newer.value
        XCTAssertNotNil(viewModel.analyticsPollRequest)
        CannedFeedURLProtocol.releaseResponse(path: ownerPath)
        await older.value

        XCTAssertNotNil(viewModel.analyticsPollRequest)
        XCTAssertEqual(viewModel.selectedPageAnalytics?.conversionFunnel.totalSignups, 3)
    }

    func testCancellingThePollStopsBeforeTheNextRefetch() async throws {
        CannedFeedURLProtocol.handlers[ownerPath] = (pendingData(), 200)
        let viewModel = try await loadedViewModel(
            polling: LandingPageAnalyticsPolling { _ in throw CancellationError() }
        )

        await viewModel.pollPendingAnalytics()

        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(ownerPath), 1)
        XCTAssertFalse(viewModel.isAnalyticsStillComputing)
    }

    func testRendersTheComputingStateInsteadOfNumbers() async throws {
        CannedFeedURLProtocol.handlers[ownerPath] = (pendingData(signups: 3), 200)
        let viewModel = try await loadedViewModel()

        let sut = LandingPagesView(viewModel: viewModel)

        XCTAssertNoThrow(try sut.inspect().find(
            text: "Computing your analytics. This page updates when they are ready."
        ))
        XCTAssertThrowsError(try sut.inspect().find(text: "0 visits"))

        await viewModel.pollPendingAnalytics()

        XCTAssertNoThrow(try sut.inspect().find(
            text: "Analytics are still being computed. Refresh in a minute."
        ))
        XCTAssertNoThrow(try sut.inspect().find(button: "Try Again"))
    }

    func testOwnerAnalyticsRouteRefreshesPendingRows() async throws {
        registerOwnerRoute()
        CannedFeedURLProtocol.queuedHandlers[ownerPath] = [(pendingData(signups: 3), 200, 0), (readyData(), 200, 0)]
        let viewModel = try routeViewModel()
        await viewModel.load()
        XCTAssertEqual(viewModel.rows, [verbatimRow(
            icon: "hourglass",
            title: "Home",
            detail: "Computing your analytics. This page updates when they are ready."
        )])

        await viewModel.pollPendingLandingAnalytics()

        XCTAssertEqual(viewModel.rows.first?.detail, "18 visits")
        XCTAssertNil(viewModel.pendingLandingAnalytics)
    }

    func testOwnerAnalyticsRouteGivesUpThenReloads() async throws {
        registerOwnerRoute()
        CannedFeedURLProtocol.handlers[ownerPath] = (pendingData(), 200)
        let viewModel = try routeViewModel()
        await viewModel.load()

        await viewModel.pollPendingLandingAnalytics()

        XCTAssertEqual(viewModel.pendingLandingAnalytics?.gaveUp, true)
        XCTAssertNil(viewModel.pendingLandingAnalytics?.pollID)
        XCTAssertEqual(
            viewModel.rows.first?.detail,
            "Analytics are still being computed. Refresh in a minute."
        )

        await viewModel.reloadLandingAnalytics()

        XCTAssertEqual(viewModel.pendingLandingAnalytics?.gaveUp, false)
    }

    func testInlineAdminAnalyticsOfferReloadOnlyAfterPollingRunsOut() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/users/alice/landing-page"] = (
            Data("""
            {"user":{"username":"alice"},"landing_page":{"id":"page-1","user_id":"user-1","title":"Home",
            "subtitle":null,"slug":"home","is_default":true,"items":[],
            "created_at":"2026-01-01T00:00:00Z","updated_at":"2026-01-01T00:00:00Z"}}
            """.utf8),
            200
        )
        CannedFeedURLProtocol.handlers["/api/v1/admin/users/alice/landing-pages/home/analytics"] = (
            Data("""
            {"landing_page":{"id":"page-1","user_id":"user-1","title":"Home","subtitle":null,"slug":"home",
            "is_default":true,"items":[],"created_at":"2026-01-01T00:00:00Z",
            "updated_at":"2026-01-01T00:00:00Z"},
            "analytics":{"status":"pending","computed_at":null,"total_visits":0,"total_clicks":0,
            "unique_visitors":0,"ctr":0,"item_clicks":[],"daily_stats":[],"utm_sources":[],
            "conversion_funnel":{"total_visits":0,"total_clicks":0,"total_signups":3,"visit_to_click_rate":0}}}
            """.utf8),
            200
        )
        let route = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/user/alice/landing"))
        let viewModel = try NativeRouteSurfaceViewModel(
            entry: route.entry,
            client: makeClient(),
            routeMatch: route.match,
            isAdministrator: true
        )

        await viewModel.load()

        XCTAssertEqual(viewModel.rows.map(\.title), ["Home", "Analytics"])
        XCTAssertEqual(viewModel.rows.last?.detail, "Computing your analytics. This page updates when they are ready.")
        viewModel.analyticsPolling = LandingPageAnalyticsPolling { _ in }
        await viewModel.pollAdminAnalytics()
        XCTAssertNil(viewModel.adminAnalyticsPollID)
        XCTAssertEqual(
            CannedFeedURLProtocol.capturedPathCount("/api/v1/admin/users/alice/landing-pages/home/analytics"),
            7
        )
        XCTAssertEqual(viewModel.rows.last?.detail, "Analytics are still being computed. Refresh in a minute.")
    }

    private func loadedViewModel(
        polling: LandingPageAnalyticsPolling = LandingPageAnalyticsPolling { _ in }
    ) async throws -> LandingPagesViewModel {
        let viewModel = try LandingPagesViewModel(client: makeClient(), analyticsPolling: polling)
        viewModel.setActivePage(makePage(id: "page-1"))
        await viewModel.loadSelectedPageAnalytics()
        return viewModel
    }

    private func routeViewModel(selectedId: String? = nil) throws -> NativeRouteSurfaceViewModel {
        let route = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/my/landing-page/home/analytics"))
        var params = route.match.params
        params["landingPageId"] = selectedId
        let viewModel = try NativeRouteSurfaceViewModel(
            entry: route.entry,
            client: makeClient(),
            routeMatch: NativeRouteMatch(path: route.match.path, template: route.match.template, params: params),
            isSignedIn: true
        )
        viewModel.analyticsPolling = LandingPageAnalyticsPolling { _ in }
        return viewModel
    }

    private func registerOwnerRoute(id: String = "page-1", slug: String = "home") {
        CannedFeedURLProtocol.handlers["/api/v1/my/landing-pages"] = (
            Data("""
            {"results":[{"id":"\(id)","user_id":"user-1","title":"Home","subtitle":null,"slug":"\(slug)",
            "is_default":true,"created_at":"2026-01-01T00:00:00Z","updated_at":"2026-01-01T00:00:00Z"}],
            "page_info":{"has_next_page":false,"end_cursor":null,"start_cursor":null}}
            """.utf8),
            200
        )
    }

    private func makePage(id: String) -> LandingPageWithItems {
        LandingPageWithItems(
            id: id,
            userId: "user-1",
            title: "Home",
            subtitle: nil,
            slug: "home",
            isDefault: true,
            createdAt: Date(timeIntervalSince1970: 1_717_000_000),
            updatedAt: Date(timeIntervalSince1970: 1_717_000_100),
            items: []
        )
    }

    private func pendingData(signups: Int = 0) -> Data {
        guard signups > 0 else { return ApiFixtureLoader.data("native.landing-page-analytics.pending") }
        return analyticsData(status: "pending", visits: 0, signups: signups)
    }

    private func readyData() -> Data {
        analyticsData(status: "ready", visits: 18, signups: 2)
    }

    private func analyticsData(status: String, visits: Int, signups: Int) -> Data {
        Data("""
        {"analytics":{"status":"\(status)","computed_at":null,"total_visits":\(visits),"total_clicks":0,
        "unique_visitors":0,"ctr":0,"item_clicks":[],"daily_stats":[],"utm_sources":[],
        "conversion_funnel":{"total_visits":\(visits),"total_clicks":0,"total_signups":\(signups),
        "visit_to_click_rate":0}}}
        """.utf8)
    }
}
