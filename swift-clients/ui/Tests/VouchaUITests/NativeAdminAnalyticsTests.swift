import Foundation
import ViewInspector
import VouchaAPI
@testable import VouchaFeatures
import XCTest

@MainActor
final class NativeAdminAnalyticsTests: NativeRouteSurfaceViewModelTestCase {
    func testProfileUpdatesOnlyPendingRowsInOrderAndPreservesSiblings() async throws {
        let surface = try await profile(pages: 3, ready: [1])
        let model = surface.viewModel
        let initial = try surface.inspect()
        XCTAssertNoThrow(try initial.find(text: "Computing your analytics. This page updates when they are ready."))
        XCTAssertThrowsError(try initial.find(text: "0 visits · 0 clicks · 3 signups"))
        CannedFeedURLProtocol.handlers[path(0)] = (response(0, pending: false), 200)
        CannedFeedURLProtocol.handlers[path(2)] = (Data("{}".utf8), 404)

        await model.pollAdminAnalytics()

        XCTAssertNil(model.adminAnalyticsPollID)
        XCTAssertEqual(model.rows.map(\.title), ["Analytics", "Page 0", "Page 1", "Page 2"])
        XCTAssertEqual(model.rows.last?.detail, "page-2")
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path(1)), 1)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path(0)), 2)
        XCTAssertNoThrow(try surface.inspect().find(text: "20 visits · 5 clicks · 3 signups"))
    }

    func testCancellationDuringWaitLeavesTheRowAvailableForReappearance() async throws {
        let model = try await profile().viewModel
        model.analyticsPolling = LandingPageAnalyticsPolling { _ in throw CancellationError() }
        await model.pollAdminAnalytics()
        XCTAssertNotNil(model.adminAnalyticsPollID)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path(0)), 1)
    }

    func testLostAccessStopsTheNextBatchAndHidesAdminRows() async throws {
        let model = try await profile(pages: 5).viewModel
        CannedFeedURLProtocol.handlers[path(1)] = (Data("{}".utf8), 403)
        await model.pollAdminAnalytics()
        XCTAssertNil(model.adminAnalyticsPollID)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path(4)), 1)
        XCTAssertTrue(model.rows.isEmpty)
    }

    func testInvalidationRejectsTheInFlightBatch() async throws {
        let model = try await profile(pages: 5).viewModel
        let suspended = path(0)
        CannedFeedURLProtocol.handlers[suspended] = (response(0, pending: false), 200)
        CannedFeedURLProtocol.suspendResponse(path: suspended)
        let task = Task { await model.pollAdminAnalytics() }
        let started = await CannedFeedURLProtocol.waitForSuspendedResponse(path: suspended)
        XCTAssertTrue(started)
        model.invalidateProductSignals()
        CannedFeedURLProtocol.releaseResponse(path: suspended)
        await task.value
        XCTAssertTrue(model.rows.isEmpty)
        XCTAssertNil(model.adminAnalyticsPollID)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path(4)), 1)
    }

    func testReloadRejectsLatePollAndNeverUsesReassignedSlug() async throws {
        let model = try await profile().viewModel
        let endpoint = path(0)
        CannedFeedURLProtocol.queuedHandlers[endpoint] = [
            (Data("{}".utf8), 403, 0), (response(9, pending: false), 200, 0)
        ]
        CannedFeedURLProtocol.suspendResponse(path: endpoint)
        let poll = Task { await model.pollAdminAnalytics() }
        let started = await CannedFeedURLProtocol.waitForSuspendedResponse(path: endpoint)
        XCTAssertTrue(started)
        let reload = Task { await model.reloadLandingAnalytics() }
        let reloading = await CannedFeedURLProtocol.waitForSuspendedResponse(path: endpoint, minimumCount: 2)
        XCTAssertTrue(reloading)
        CannedFeedURLProtocol.releaseNewestResponse(path: endpoint)
        await reload.value
        CannedFeedURLProtocol.releaseResponse(path: endpoint)
        await poll.value
        XCTAssertEqual(model.rows.map(\.title), ["Analytics", "Page 0"])
        XCTAssertEqual(model.rows.last?.detail, "page-0")
        XCTAssertNil(model.adminAnalyticsPollID)
    }

    func testInterruptedInitialProfileFetchRetriesWhenReopened() async throws {
        let surface = try makeProfile(pages: 1, ready: [])
        try await cancelAndReopen(surface.viewModel)
        XCTAssertEqual(surface.viewModel.rows.map(\.title), ["Analytics", "Page 0"])
        XCTAssertNoThrow(try surface.inspect().find(text: "20 visits · 5 clicks · 3 signups"))
    }

    func testInterruptedInitialPublicPageFetchRetriesWhenReopened() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/users/alice/landing-page"] = (Data("""
        {"user":{"username":"alice"},"landing_page":\(page(0))}
        """.utf8), 200)
        CannedFeedURLProtocol.handlers[path(0)] = (response(0, pending: true), 200)
        let route = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/user/alice/landing"))
        let model = try NativeRouteSurfaceViewModel(
            entry: route.entry, client: makeClient(), routeMatch: route.match, isAdministrator: true
        )
        try await cancelAndReopen(model)
        XCTAssertEqual(model.rows.first?.title, "Page 0")
        XCTAssertGreaterThan(model.rows.count, 1)
    }

    func testRapidProfileReturnRearmsTheVisibleLoadTask() async throws {
        registerProfile(pages: 1, ready: [])
        let model = try await reopenBeforeCancellationCompletes("/user/alice")
        XCTAssertEqual(model.rows.map(\.title), ["Analytics", "Page 0"])
        XCTAssertEqual(model.rows.last?.detail, "20 visits · 5 clicks · 3 signups")
    }

    func testRapidPublicPageReturnRearmsTheVisibleLoadTask() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/users/alice/landing-page"] = (Data("""
        {"user":{"username":"alice"},"landing_page":\(page(0))}
        """.utf8), 200)
        CannedFeedURLProtocol.handlers[path(0)] = (response(0, pending: true), 200)
        let model = try await reopenBeforeCancellationCompletes("/user/alice/landing")
        XCTAssertEqual(model.rows.first?.title, "Page 0")
        XCTAssertGreaterThan(model.rows.count, 1)
    }

    private func reopenBeforeCancellationCompletes(_ pathString: String) async throws -> NativeRouteSurfaceViewModel {
        let route = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: pathString))
        let surface = try NativeRouteDestinationSurface(
            entry: route.entry, client: makeClient(), routeMatch: route.match, routeQuery: nil,
            isSignedIn: true, isAdministrator: true, showSignIn: {}
        )
        let model = surface.viewModel
        let endpoint = path(0)
        CannedFeedURLProtocol.suspendResponse(path: endpoint)
        let task = Task { await model.load() }
        let started = await CannedFeedURLProtocol.waitForSuspendedResponse(path: endpoint)
        XCTAssertTrue(started)
        task.cancel()
        let returningID = surface.authLoadTaskId
        await model.load()
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(endpoint), 1)
        CannedFeedURLProtocol.releaseResponse(path: endpoint)
        await task.value

        XCTAssertNotEqual(surface.authLoadTaskId, returningID)
        CannedFeedURLProtocol.handlers[endpoint] = (response(0, pending: false), 200)
        let retryID = surface.authLoadTaskId
        try await surface.inspect().group().callTask(id: retryID)
        XCTAssertEqual(surface.authLoadTaskId, retryID)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(endpoint), 2)
        return model
    }

    private func cancelAndReopen(_ model: NativeRouteSurfaceViewModel) async throws {
        let endpoint = path(0)
        CannedFeedURLProtocol.suspendResponse(path: endpoint)
        let task = Task { await model.load() }
        let started = await CannedFeedURLProtocol.waitForSuspendedResponse(path: endpoint)
        XCTAssertTrue(started)
        task.cancel()
        CannedFeedURLProtocol.releaseResponse(path: endpoint)
        await task.value
        XCTAssertNil(model.adminAnalyticsPollID)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(endpoint), 1)
        CannedFeedURLProtocol.handlers[endpoint] = (response(0, pending: false), 200)

        await model.load()

        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(endpoint), 2)
    }

    private func profile(pages: Int = 1, ready: Set<Int> = []) async throws -> NativeUserProfileSurface {
        let surface = try makeProfile(pages: pages, ready: ready)
        await surface.viewModel.load()
        XCTAssertNotNil(surface.viewModel.adminAnalyticsPollID)
        return surface
    }

    private func registerProfile(pages: Int, ready: Set<Int>) {
        CannedFeedURLProtocol.handlers["/api/v1/users/alice"] = (Data("""
        {"user":{"id":"user-1","username":"alice","name":"Alice"},"profile_links":[]}
        """.utf8), 200)
        let summaries = (0 ..< pages).map { page($0) }.joined(separator: ",")
        CannedFeedURLProtocol.handlers["/api/v1/admin/users/user-1/landing-pages"] = (Data("""
        {"results":[\(summaries)],"page_info":{"has_next_page":false,"end_cursor":null,"start_cursor":null}}
        """.utf8), 200)
        for index in 0 ..< pages {
            CannedFeedURLProtocol.handlers[path(index)] = (response(index, pending: !ready.contains(index)), 200)
        }
    }

    private func makeProfile(pages: Int, ready: Set<Int>) throws -> NativeUserProfileSurface {
        registerProfile(pages: pages, ready: ready)
        let route = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/user/alice"))
        let model = try NativeRouteSurfaceViewModel(
            entry: route.entry, client: makeClient(), routeMatch: route.match, isAdministrator: true
        )
        model.analyticsPolling = LandingPageAnalyticsPolling { _ in }
        return NativeUserProfileSurface(
            entry: route.entry, viewModel: model, isSignedIn: true, isAdministrator: true, currentUserId: "admin",
            turnstileSiteKey: nil, showSignIn: {}, onNavigate: { _ in }
        )
    }

    private func path(_ index: Int) -> String {
        "/api/v1/admin/users/alice/landing-pages/page-\(index)/analytics"
    }

    private func page(_ index: Int) -> String {
        """
        {"id":"page-\(index)","user_id":"user-1","title":"Page \(index)","subtitle":null,
        "slug":"page-\(index)","is_default":false,"items":[],
        "created_at":"2026-01-01T00:00:00Z","updated_at":"2026-01-01T00:00:00Z"}
        """
    }

    private func response(_ index: Int, pending: Bool) -> Data {
        let visits = pending ? 0 : 20 + index
        let clicks = pending ? 0 : 5
        return Data("""
        {"landing_page":\(page(index)),
        "analytics":{"status":"\(pending ? "pending" : "ready")","computed_at":null,
        "total_visits":\(visits),"total_clicks":\(clicks),"unique_visitors":0,
        "ctr":0,"item_clicks":[],"daily_stats":[],"utm_sources":[],
        "conversion_funnel":{"total_visits":\(visits),"total_clicks":\(clicks),
        "total_signups":3,"visit_to_click_rate":0}}}
        """.utf8)
    }
}
