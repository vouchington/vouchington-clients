import Foundation
import SwiftUI
import ViewInspector
@testable import VouchaFeatures
import VouchaModels
import XCTest

@MainActor
final class NativeOmnisearchTests: NativeRouteSurfaceViewModelTestCase {
    private let search = "/api/v1/search"

    override func setUp() {
        super.setUp()
        CannedFeedURLProtocol.handlers[search] = (ApiFixtureLoader.data("native.search.combined"), 200)
    }

    func testSearchWordLimitUsesResponseMaximumAndClearsOnCorrection() async throws {
        let model = try NativeRouteSurfaceViewModel(entry: entry(for: .webSearch), client: makeClient())
        let view = NativeSearchSurface(viewModel: model)
        CannedFeedURLProtocol.handlers[search] = (Data(#"{"code":"NAME_SEARCH_TOO_LONG","limit":2}"#.utf8), 422)
        await model.search(query: "one two three")
        XCTAssertNoThrow(try view.inspect().find(text: "Use 2 words or fewer."))
        CannedFeedURLProtocol.handlers[search] = (ApiFixtureLoader.data("native.search.combined"), 200)
        await model.search(query: "typed")
        XCTAssertThrowsError(try view.inspect().find(text: "Use 2 words or fewer."))
        XCTAssertFalse(model.rows.isEmpty)
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.last?.query, "q=typed&limit=10")
    }

    func testSearchDoesNotInventWordLimitForOtherFailures() async throws {
        let model = try NativeRouteSurfaceViewModel(entry: entry(for: .webSearch), client: makeClient())
        for body in [#"{"code":"NAME_SEARCH_TOO_LONG","limit":0}"#, #"{"code":"OTHER","limit":2}"#] {
            CannedFeedURLProtocol.handlers[search] = (Data(body.utf8), 422)
            await model.search(query: "one two three")
            guard case .error = model.state else { return XCTFail("Expected the normal error state") }
            XCTAssertNil(model.searchWordLimit)
        }
    }

    func testWebSearchExplainsOfflineRateLimitAndServiceFailuresBeforeRetry() async throws {
        let path = "/api/v1/web-search"
        let client = try makeClient()
        let results = NativeWebResults()
        results.selected = true
        let view = NativeWebResultsView(results: results, client: client)
        for (status, message) in [
            (0, "Unable to connect. Please try again."),
            (429, "Too many requests. Please try again later."),
            (503, "Service temporarily unavailable. Please try again later.")
        ] {
            CannedFeedURLProtocol.reset()
            if status == 0 {
                CannedFeedURLProtocol.errors[path] = URLError(.notConnectedToInternet)
            } else {
                CannedFeedURLProtocol.handlers[path] = (Data("{}".utf8), status)
            }
            results.reset()
            await results.load(query: "trees", client: client)
            XCTAssertNoThrow(try view.inspect().find(text: message))
            XCTAssertNoThrow(try view.inspect().find(button: "Try Again"))
            XCTAssertTrue(results.pages.items.isEmpty)
        }
    }

    func testWebResultsKeepTheFirstPageForRetryAndForwardTheOpaqueCursor() async throws {
        let path = "/api/v1/web-search"
        let client = try makeClient()
        let model = try NativeRouteSurfaceViewModel(entry: entry(for: .webSearch), client: client)
        let view = NativeSearchSurface(viewModel: model)
        try await ViewHosting.host(view) {
            CannedFeedURLProtocol.handlers[path] = (Data("""
            {"results":[{"url":{"id":"a","url":"https://example.com/a"},"snippet":"⟦MARK⟧First⟦/MARK⟧ ⟦MARK⟧hit⟦/MARK⟧"},
                        {"url":{"id":"bad","url":"file:///private"}}],
             "page_info":{"has_next_page":true,"end_cursor":"xy+/="}}
            """.utf8), 200)
            try view.inspect().find(ViewType.TextField.self).setInput("  trees  ")
            try view.inspect().find(button: "Web Search").tap()
            await waitForPage { model.webResults.pages.hasLoadedPage }
            XCTAssertEqual(model.webResults.pages.items.map(\.id), ["a"])
            XCTAssertNoThrow(try view.inspect().find(text: "First hit"))
            XCTAssertNoThrow(try view.inspect().find(button: "Load more"))
            CannedFeedURLProtocol.handlers[path] = (Data("{}".utf8), 503)
            try view.inspect().find(button: "Load more").tap()
            await waitForPage { model.webResults.pages.lastError != nil }
            XCTAssertNoThrow(try view.inspect().find(text: "First hit"))
            XCTAssertNoThrow(try view.inspect().find(button: "Try Again"))
            XCTAssertNoThrow(try view.inspect().find(text: "Service temporarily unavailable. Please try again later."))
            CannedFeedURLProtocol.handlers[path] = (Data("""
            {"results":[{"url":{"id":"a","url":"https://example.com/a"}},
                        {"url":{"id":"b","url":"https://example.com/b"},"snippet":"Next hit"}],
             "page_info":{"has_next_page":false}}
            """.utf8), 200)
            try view.inspect().find(button: "Try Again").tap()
            await waitForPage { model.webResults.pages.items.count == 2 }
            XCTAssertEqual(model.webResults.pages.items.map(\.id), ["a", "b"])
            XCTAssertNoThrow(try view.inspect().find(text: "First hit"))
            XCTAssertNoThrow(try view.inspect().find(text: "Next hit"))
            XCTAssertThrowsError(try view.inspect().find(button: "Load more"))
            let urls = CannedFeedURLProtocol.capturedURLs
            XCTAssertEqual(urls.map(\.path), [path, path, path])
            for url in urls.suffix(2) {
                let query = try XCTUnwrap(URLComponents(url: url, resolvingAgainstBaseURL: false)?.queryItems)
                XCTAssertEqual(query.first { $0.name == "after" }?.value, "xy+/=")
                XCTAssertEqual(query.first { $0.name == "query" }?.value, "trees")
            }
            try view.inspect().find(ViewType.TextField.self).setInput("")
            try view.inspect().find(button: "All").tap()
            XCTAssertFalse(model.webResults.selected)
        }
    }

    private func waitForPage(_ condition: @escaping @MainActor () -> Bool) async {
        let ready = expectation(description: "Web result state changed")
        var active = true
        defer { active = false }
        func observe() {
            guard active else { return }
            let matched = withObservationTracking { condition() } onChange: {
                Task { @MainActor in observe() }
            }
            if matched {
                active = false
                ready.fulfill()
            }
        }
        observe()
        await fulfillment(of: [ready], timeout: 2)
    }

    func testCombinedResultsOpenProfilesSourcesAndReadOnlyLists() async throws {
        let client = try makeClient()
        let model = try NativeRouteSurfaceViewModel(entry: entry(for: .webSearch), client: client, isSignedIn: true)
        let view = NativeSearchSurface(viewModel: model) { _ in XCTFail("Search must stay on its stack") }
        await model.search(query: "typed")
        XCTAssertEqual(model.searchSections.map { uiEnglish($0.title) }, ["People", "Sources", "Lists"])
        XCTAssertEqual(model.rows.first { $0.title == "Typed News" }?.detail, "https://news.example.com/feed.xml")
        XCTAssertNoThrow(try view.inspect().find(button: "People"))

        let links = try view.inspect().findAll(ViewType.NavigationLink.self)
        let matches = try links.map { try $0.value(NativeRouteMatch.self) }
        XCTAssertEqual(matches.map(\.path), ["/user/70000000-0000-7000-8000-000000001101", "/source/typed-news"])
        XCTAssertEqual(matches.first?.param("idOrUsername"), "70000000-0000-7000-8000-000000001101")
        XCTAssertEqual(matches.last?.param("idOrSlug"), "typed-news")
        let source = try XCTUnwrap(model.searchSections[1].rows.first)
        XCTAssertNil(model.searchSections.first?.detailMatch(for: source))
        try tapResult("Typed lists", in: view)
        let list = try XCTUnwrap(model.openedSearchList)
        XCTAssertEqual(list.id, "70000000-0000-7000-8000-000000001102")
        let itemsPath = "/api/v1/lists/\(list.id)/items"
        CannedFeedURLProtocol.handlers[itemsPath] = (ApiFixtureLoader.data("native.list-items.default"), 200)
        let page = PublicSearchListView(client: client, list: list)
        try await page.inspect().find(ViewType.ScrollView.self).callTask()
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.map(\.path), [search, itemsPath])
        XCTAssertNoThrow(try page.inspect().find(text: "Saved article"))
        XCTAssertThrowsError(try page.inspect().find(button: "Delete"))
    }

    func testSourceLinkKeepsGroupAndResultsWhenReturningToSearch() async throws {
        let model = try NativeRouteSurfaceViewModel(entry: entry(for: .webSearch), client: makeClient())
        model.searchGroup = .sources
        await model.search(query: "typed")
        let view = NativeSearchSurface(viewModel: model)
        let link = try view.inspect().find(ViewType.NavigationLink.self)
        let target = try link.value(NativeRouteMatch.self)
        // The destination surface calls load again when a pushed detail is popped.
        await model.load()
        XCTAssertEqual(model.searchGroup, .sources)
        XCTAssertEqual(try view.inspect().find(ViewType.NavigationLink.self).value(NativeRouteMatch.self), target)
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.map(\.query), ["q=typed&limit=10&group=sources"])
    }

    func testGroupChangesOnlySendCommandTabNames() async throws {
        let model = try NativeRouteSurfaceViewModel(
            entry: entry(for: .webSearch),
            client: makeClient(),
            isSignedIn: true
        )
        let view = NativeSearchSurface(viewModel: model)
        await model.search(query: "private")
        for title in ["People", "People", "Sources", "Lists", "All"] {
            try view.inspect().find(button: title).tap()
            await settleProductSignals(model)
        }
        let events = try CannedFeedURLProtocol.capturedRequests.filter { $0.url.path == "/api/v1/events" }.flatMap {
            let data = try Data(XCTUnwrap($0.body).utf8)
            return try JSONDecoder().decode([String: [[String: String]]].self, from: data)["events"] ?? []
        }
        XCTAssertEqual(events, ["people", "sources", "lists", "all"].map {
            ["type": "filter", "search_kind": "command", "filter_name": "tab", "filter_value": $0]
        })
    }

    func testSignedOutSearchOmitsPeopleEvenWhenReturned() async throws {
        let model = try NativeRouteSurfaceViewModel(entry: entry(for: .webSearch), client: makeClient())
        await model.search(query: "typed")
        let view = NativeSearchSurface(viewModel: model)
        XCTAssertEqual(model.rows.map(\.title), ["Typed News", "Typed lists"])
        XCTAssertThrowsError(try view.inspect().find(button: "People"))
        try view.inspect().find(button: "Sources").tap()
        XCTAssertEqual(model.searchGroup, .sources)
        try view.inspect().find(button: "Lists").tap()
        XCTAssertEqual(model.searchGroup, .lists)
        try view.inspect().find(button: "All").tap()
        XCTAssertNil(model.searchGroup)
    }

    func testGroupFailuresReplaceEarlierResultsWithRetryableErrors() async throws {
        let model = try NativeRouteSurfaceViewModel(
            entry: entry(for: .webSearch),
            client: makeClient(),
            isSignedIn: true
        )
        await model.search(query: "typed")
        CannedFeedURLProtocol.handlers[search] = (Data("{}".utf8), 503)
        for group in OmnisearchGroup.allCases {
            model.searchGroup = group
            await model.search(query: "typed")
            XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.last?.query, "q=typed&limit=10&group=\(group.rawValue)")
            XCTAssertTrue(model.searchSections.isEmpty)
            XCTAssertTrue(model.rows.isEmpty)
            guard case .error = model.state else { return XCTFail("Expected an error for \(group)") }
            XCTAssertNoThrow(try NativeSearchSurface(viewModel: model).inspect().find(button: "Try Again"))
        }
    }

    private func tapResult(_ title: String, in view: NativeSearchSurface) throws {
        let buttons = try view.inspect().findAll(ViewType.Button.self) {
            (try? $0.labelView().find(text: title)) != nil
        }
        try XCTUnwrap(buttons.first).tap()
    }
}
