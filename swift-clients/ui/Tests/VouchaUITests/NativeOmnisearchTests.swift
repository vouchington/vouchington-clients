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

    func testCombinedResultsOpenProfilesSourcesAndReadOnlyLists() async throws {
        let client = try makeClient()
        let model = try NativeRouteSurfaceViewModel(entry: entry(for: .webSearch), client: client, isSignedIn: true)
        var path: String?
        let view = NativeSearchSurface(viewModel: model) { path = $0 }
        await model.search(query: "typed")
        XCTAssertEqual(model.searchSections.map { uiEnglish($0.title) }, ["People", "Sources", "Lists"])
        XCTAssertEqual(model.rows.first { $0.title == "Typed News" }?.detail, "https://news.example.com/feed.xml")
        XCTAssertNoThrow(try view.inspect().find(button: "People"))

        try tapResult("typed_ada", in: view)
        XCTAssertEqual(path, "/user/70000000-0000-7000-8000-000000001101")
        try tapResult("Typed News", in: view)
        XCTAssertEqual(path, "/source/typed-news")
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
