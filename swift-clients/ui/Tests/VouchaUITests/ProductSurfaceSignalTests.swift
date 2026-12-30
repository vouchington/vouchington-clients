import Foundation
@testable import VouchaAPI
import VouchaCore
@testable import VouchaFeatures
import XCTest

@MainActor
final class ProductSurfaceSignalTests: NativeRouteSurfaceViewModelTestCase {
    func testSignedOutPublicLandingPageDoesNotRecordAVisit() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/users/alice/landing-pages/bonus"] = (publicPageData, 200)
        let match = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/landing/alice/bonus")?.match)
        let viewModel = try NativeRouteSurfaceViewModel(
            entry: entry(for: .landingPages),
            client: makeClient(),
            routeMatch: match,
            routeQuery: "utm_source=newsletter&utm_medium=email&ref=ignored"
        )

        await viewModel.load()
        await settleProductSignals(viewModel)

        XCTAssertFalse(CannedFeedURLProtocol.capturedURLs.contains { $0.path.hasSuffix("/events") })
        XCTAssertEqual(viewModel.rows.first?.title, "Bonus")
    }

    func testSignedInPublicLandingVisitOmitsAllQueryAttribution() async throws {
        let visitPath = "/api/v1/events"
        CannedFeedURLProtocol.handlers["/api/v1/users/alice/landing-pages/bonus"] = (publicPageData, 200)
        let match = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/landing/alice/bonus")?.match)
        let viewModel = try NativeRouteSurfaceViewModel(
            entry: entry(for: .landingPages),
            client: makeClient(),
            routeMatch: match,
            routeQuery: "utm_source=alice%40example.com&utm_medium=alice_username"
                + "&utm_campaign=192.0.2.1&utm_content=private&ref=alice%40example.com",
            isSignedIn: true
        )

        await viewModel.load()
        await settleProductSignals(viewModel)
        await viewModel.load()
        await settleProductSignals(viewModel)

        let visits = CannedFeedURLProtocol.capturedRequests.filter { $0.url.path == visitPath }
        XCTAssertEqual(visits.count, 1)
        XCTAssertEqual(visits.first?.method, "POST")
        let batch = try JSONDecoder().decode(
            [String: [[String: String]]].self, from: Data((visits.first?.body ?? "").utf8)
        )
        XCTAssertEqual(
            batch,
            ["events": [[
                "type": "page_view",
                "page_kind": "landing_page",
                "page_id": "00000000-0000-7000-8000-000000000002"
            ]]]
        )
        XCTAssertEqual(viewModel.rows.first?.title, "Bonus")
    }

    func testCachedReactivationAlsoOmitsRefAndCampaignStrings() async throws {
        let visitPath = "/api/v1/events"
        CannedFeedURLProtocol.handlers["/api/v1/users/alice/landing-pages/bonus"] = (publicPageData, 200)
        let match = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/landing/alice/bonus")?.match)
        let viewModel = try NativeRouteSurfaceViewModel(
            entry: entry(for: .landingPages),
            client: makeClient(),
            routeMatch: match,
            routeQuery: "utm_source=%20&ref=alice%40example.com&utm_campaign=192.0.2.1"
                + "&utm_content=alice_username",
            isSignedIn: true
        )

        await viewModel.load()
        await settleProductSignals(viewModel)

        viewModel.endProductSurfaceActivation()
        viewModel.beginProductSurfaceActivation()
        await settleProductSignals(viewModel)
        let visits = CannedFeedURLProtocol.capturedRequests.filter { $0.url.path == visitPath }
        XCTAssertEqual(visits.count, 2)
        for visit in visits {
            let batch = try JSONDecoder().decode(
                [String: [[String: String]]].self, from: Data((visit.body ?? "").utf8)
            )
            XCTAssertEqual(
                batch,
                ["events": [[
                    "type": "page_view",
                    "page_kind": "landing_page",
                    "page_id": "00000000-0000-7000-8000-000000000002"
                ]]]
            )
            XCTAssertNil(visit.url.query)
        }
    }

    func testFailedVisitDoesNotFailThePageOrSendASecondRequest() async throws {
        let visitPath = "/api/v1/events"
        CannedFeedURLProtocol.handlers["/api/v1/users/alice/landing-pages/bonus"] = (publicPageData, 200)
        CannedFeedURLProtocol.handlers[visitPath] = (Data("{}".utf8), 500)
        let match = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/landing/alice/bonus")?.match)
        let viewModel = try NativeRouteSurfaceViewModel(
            entry: entry(for: .landingPages),
            client: makeClient(),
            routeMatch: match,
            isSignedIn: true
        )

        await viewModel.load()
        await settleProductSignals(viewModel)
        await viewModel.load()
        await settleProductSignals(viewModel)

        XCTAssertEqual(CannedFeedURLProtocol.capturedRequests.filter { $0.url.path == visitPath }.count, 1)
        guard case .loaded = viewModel.state else {
            return XCTFail("Expected the public page to stay loaded when the visit signal fails")
        }
    }

    func testOwnerLandingPageDoesNotRecordAVisit() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/my/landing-pages"] = (Data(#"""
        {"results":[{"id":"00000000-0000-7000-8000-000000000002","title":"Home","slug":"home","is_default":true}]}
        """#.utf8), 200)
        CannedFeedURLProtocol.handlers["/api/v1/my/landing-pages/candidates"] = (Data(#"""
        {"candidates":{"profile_links":[],"reviews":[],"referral_links":[]}}
        """#.utf8), 200)
        let viewModel = try NativeRouteSurfaceViewModel(entry: entry(for: .landingPages), client: makeClient())

        await viewModel.load()

        XCTAssertFalse(CannedFeedURLProtocol.capturedURLs.contains { $0.path.hasSuffix("/events") })
        XCTAssertEqual(viewModel.rows.first?.title, "Home")
    }

    func testRssSourceViewIsRecordedOnceAndAFailedSignalDoesNotHideTheSource() async throws {
        let viewPath = "/api/v1/events"
        CannedFeedURLProtocol.handlers["/api/v1/rss-feeds"] = (Data(#"""
        {"results":[{"id":"00000000-0000-7000-8000-000000000001","title":"Native Source","feed_type":"article","rss_feed_url":{"url":"https://example.com/rss"}}]}
        """#.utf8), 200)
        CannedFeedURLProtocol.handlers["/api/v1/bookmarks/rss_feed/00000000-0000-7000-8000-000000000001"] = (
            Data(#"{"bookmarks":{}}"#.utf8),
            200
        )
        CannedFeedURLProtocol.handlers["/api/v1/rss-feeds/00000000-0000-7000-8000-000000000001"] = (
            Data(#"{"can_view_latest_crawl":false}"#.utf8),
            200
        )
        CannedFeedURLProtocol.handlers[viewPath] = (Data("{}".utf8), 500)
        let route = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/source/native-source"))
        let viewModel = try NativeRouteSurfaceViewModel(
            entry: entry(for: .sourceDetail),
            client: makeClient(),
            routeMatch: route.match,
            isSignedIn: true
        )

        await viewModel.load()
        await settleProductSignals(viewModel)
        await viewModel.load()
        await settleProductSignals(viewModel)

        XCTAssertEqual(CannedFeedURLProtocol.capturedRequests.filter { $0.url.path == viewPath }.count, 1)
        XCTAssertEqual(viewModel.rows.first?.title, "Native Source")
    }

    func testFocusedItemRecordsOneViewBeforeAFailedDetailRequest() async throws {
        let viewPath = "/api/v1/events"
        CannedFeedURLProtocol.handlers[viewPath] = (Data("{}".utf8), 500)
        CannedFeedURLProtocol.handlers["/api/v1/rss-feed-items/00000000-0000-7000-8000-000000000003"] = (
            Data("{}".utf8),
            500
        )
        let viewModel = try makeFocusedViewModel(isSignedIn: true)

        await viewModel.load()
        await settleProductSignals(viewModel)
        await viewModel.load()
        await settleProductSignals(viewModel)

        XCTAssertEqual(CannedFeedURLProtocol.capturedRequests.filter { $0.url.path == viewPath }.count, 1)
        guard case .error = viewModel.state else {
            return XCTFail("Expected the detail failure to remain visible")
        }
    }

    func testSignedOutLandingItemClickDoesNotPost() throws {
        let viewModel = try NativeRouteSurfaceViewModel(entry: entry(for: .landingPages), client: makeClient())

        viewModel.recordPublicLandingItemClick(
            landingPageId: "00000000-0000-7000-8000-000000000002",
            itemId: "00000000-0000-7000-8000-000000000003"
        )

        XCTAssertTrue(CannedFeedURLProtocol.capturedRequests.isEmpty)
        XCTAssertNil(viewModel.productQueue.productSignalTask)
    }

    func testSignedOutRssSourceAndFocusedItemDoNotRecordViews() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/rss-feeds"] = (Data(#"""
        {"results":[{"id":"00000000-0000-7000-8000-000000000001","title":"Native Source","feed_type":"article","rss_feed_url":{"url":"https://example.com/rss"}}]}
        """#.utf8), 200)
        CannedFeedURLProtocol.handlers["/api/v1/bookmarks/rss_feed/00000000-0000-7000-8000-000000000001"] = (
            Data(#"{"bookmarks":{}}"#.utf8),
            200
        )
        CannedFeedURLProtocol.handlers["/api/v1/rss-feeds/00000000-0000-7000-8000-000000000001"] = (
            Data(#"{"can_view_latest_crawl":false}"#.utf8),
            200
        )
        let route = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/source/native-source"))
        let source = try NativeRouteSurfaceViewModel(
            entry: entry(for: .sourceDetail),
            client: makeClient(),
            routeMatch: route.match
        )
        let focused = try makeFocusedViewModel()

        await source.load()
        await settleProductSignals(source)
        await focused.load()
        await settleProductSignals(focused)

        XCTAssertFalse(CannedFeedURLProtocol.capturedURLs.contains { $0.path.hasSuffix("/events") })
        XCTAssertEqual(source.rows.first?.title, "Native Source")
    }

    func testLandingItemClickWithoutAClientDoesNotPost() throws {
        let viewModel = try NativeRouteSurfaceViewModel(entry: entry(for: .landingPages), client: nil)

        viewModel.recordPublicLandingItemClick(
            landingPageId: "00000000-0000-7000-8000-000000000002",
            itemId: "00000000-0000-7000-8000-000000000003"
        )

        XCTAssertTrue(CannedFeedURLProtocol.capturedRequests.isEmpty)
        XCTAssertNil(viewModel.productQueue.productSignalTask)
    }

    func testLandingItemActivationPostsOneClickPerActivation() async throws {
        let clickPath = "/api/v1/events"
        CannedFeedURLProtocol.handlers[clickPath] = (Data("{}".utf8), 500)
        let viewModel = try NativeRouteSurfaceViewModel(
            entry: entry(for: .landingPages),
            client: makeClient(),
            isSignedIn: true
        )

        viewModel.recordPublicLandingItemClick(
            landingPageId: "00000000-0000-7000-8000-000000000002",
            itemId: "00000000-0000-7000-8000-000000000003",
            groupMemberId: "00000000-0000-7000-8000-000000000004"
        )
        await settleProductSignals(viewModel)
        viewModel.recordPublicLandingItemClick(
            landingPageId: "00000000-0000-7000-8000-000000000002",
            itemId: "00000000-0000-7000-8000-000000000003"
        )
        await settleProductSignals(viewModel)

        let clicks = CannedFeedURLProtocol.capturedRequests.filter { $0.url.path == clickPath }
        XCTAssertEqual(clicks.count, 2)
        XCTAssertEqual(clicks.map(\.method), ["POST", "POST"])
        let first = try events(clicks[0].body)
        XCTAssertEqual(first, [[
            "type": "click", "page_kind": "landing_page", "page_id": "00000000-0000-7000-8000-000000000002",
            "target_kind": "item", "target_id": "00000000-0000-7000-8000-000000000003",
            "group_member_id": "00000000-0000-7000-8000-000000000004"
        ]])
        let second = try events(clicks[1].body)
        XCTAssertEqual(second, [[
            "type": "click", "page_kind": "landing_page", "page_id": "00000000-0000-7000-8000-000000000002",
            "target_kind": "item", "target_id": "00000000-0000-7000-8000-000000000003"
        ]])
    }

    private func events(_ body: String?) throws -> [[String: String]] {
        let data = try Data(XCTUnwrap(body).utf8)
        let batch = try JSONDecoder().decode([String: [[String: String]]].self, from: data)
        return try XCTUnwrap(batch["events"])
    }

    func testBurstBatchesValidSiblingsAndNeverReplaysPartialAcceptance() async throws {
        let client = try makeClient()
        let model = try NativeRouteSurfaceViewModel(entry: entry(for: .landingPages), client: client, isSignedIn: true)
        CannedFeedURLProtocol.handlers["/api/v1/events"] = (Data(#"{"accepted":1,"rejected":1}"#.utf8), 200)
        model.recordRssFeedView(feedId: "00000000-0000-7000-8000-000000000001")
        model.recordPublicLandingItemClick(landingPageId: "00000000-0000-7000-8000-000000000002", itemId: "malformed")
        model.recordPublicLandingItemClick(
            landingPageId: "00000000-0000-7000-8000-000000000002",
            itemId: "00000000-0000-7000-8000-000000000003"
        )
        await settleProductSignals(model)
        let requests = CannedFeedURLProtocol.capturedRequests
        XCTAssertEqual(requests.map(\.url.path), ["/api/v1/events"])
        let batch = try events(requests.first?.body)
        XCTAssertEqual(batch.map { $0["page_kind"] }, ["rss_feed", "landing_page"])
        XCTAssertEqual(batch.map { $0["type"] }, ["page_view", "click"])
    }

    func testRangeSelectionNavigatesButDoesNotReportWhenPrivateOrFenced() async throws {
        for control in ["Sec-GPC", "signed-out", "session-replaced"] {
            let configuration = URLSessionConfiguration.ephemeral
            if control == "Sec-GPC" { configuration.httpAdditionalHeaders = [control: "1"] }
            let client = try APIClient(
                config: AppConfig(baseURL: XCTUnwrap(URL(string: "http://localhost:2999")), turnstileSiteKey: "test"),
                protocolClasses: [CannedFeedURLProtocol.self], sessionConfiguration: configuration
            )
            let model = try NativeRouteSurfaceViewModel(
                entry: entry(for: .postsBrowse), client: client, isSignedIn: control != "signed-out"
            )
            var paths: [String] = []
            model.selectPostTimeRange(.lastWeek) { paths.append($0) }
            XCTAssertEqual(paths, ["/posts?time_range=1w"])
            if control == "session-replaced" {
                XCTAssertNotNil(model.productQueue.productSignalTask)
                client.fenceSessionRequests()
            }
            await settleProductSignals(model)
        }
        XCTAssertTrue(CannedFeedURLProtocol.capturedRequests.isEmpty)
    }

    func testPrivacyControlAndSessionReplacementDiscardPendingEvents() async throws {
        for control in ["Sec-GPC", "x-voucha-gpc", "absent"] {
            let configuration = URLSessionConfiguration.ephemeral
            configuration.httpAdditionalHeaders = [control: "1"]
            let client = try APIClient(
                config: AppConfig(baseURL: XCTUnwrap(URL(string: "http://localhost:2999")), turnstileSiteKey: "test"),
                protocolClasses: [CannedFeedURLProtocol.self], sessionConfiguration: configuration
            )
            let model = try NativeRouteSurfaceViewModel(
                entry: entry(for: .landingPages), client: client, isSignedIn: true
            )
            model.recordRssFeedView(feedId: "00000000-0000-7000-8000-000000000001")
            if control == "absent" {
                XCTAssertNotNil(model.productQueue.productSignalTask)
                client.fenceSessionRequests()
            }
            await settleProductSignals(model)
        }
        XCTAssertTrue(CannedFeedURLProtocol.capturedRequests.isEmpty)
    }

    private var publicPageData: Data {
        Data(#"""
        {"user":{"username":"alice"},"landing_page":{"id":"00000000-0000-7000-8000-000000000002","title":"Bonus","subtitle":"Public","slug":"bonus","is_default":false,"items":[],
        "user_id":"user-1","created_at":"2026-01-01T00:00:00Z","updated_at":"2026-01-01T00:00:00Z"}}
        """#.utf8)
    }

    private func makeFocusedViewModel(isSignedIn: Bool = false) throws -> NativeRouteSurfaceViewModel {
        let route = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/podcast-episodes"))
        return try NativeRouteSurfaceViewModel(
            entry: route.entry,
            client: makeClient(),
            routeMatch: route.match,
            routeQuery: "rss_item=00000000-0000-7000-8000-000000000003",
            isSignedIn: isSignedIn
        )
    }
}
