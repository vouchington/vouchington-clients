import Foundation
import ViewInspector
@testable import VouchaAPI
import VouchaAuth
import VouchaCore
@testable import VouchaDesignSystem
@testable import VouchaFeatures
import XCTest

@MainActor
final class RSSFeedListViewEmptyPageTests: XCTestCase {
    private let path = "/api/v1/feeds/rss_feed_items/any"

    override func setUp() {
        super.setUp()
        CannedFeedURLProtocol.reset()
    }

    override func tearDown() {
        CannedFeedURLProtocol.reset()
        super.tearDown()
    }

    private func page(ids: [String], hasMore: Bool) -> Data {
        let results = ids.map { #"{"id":"\#($0)","entity_id":"\#($0)"}"# }.joined(separator: ",")
        let items = ids.map { #""\#($0)":{"id":"\#($0)","rss_feed_id":"f","title":"Item"}"# }.joined(separator: ",")
        let cursor = hasMore ? #""next""# : "null"
        return Data(
            #"{"results":[\#(results)],"page_info":{"has_next_page":\#(hasMore),"end_cursor":\#(cursor)},"rss_feed_items":{\#(items)}}"#
                .utf8
        )
    }

    private func makeSut(pages: [Data]) async -> (RSSFeedListView, RSSFeedListViewModel) {
        CannedFeedURLProtocol.queuedHandlers[path] = pages.map { ($0, 200, 0) }
        let client = APIClient(
            config: AppConfig(baseURL: URL(string: "http://localhost:2999")!, turnstileSiteKey: "test-site-key"),
            cookieStorage: HTTPCookieStorage(),
            protocolClasses: [CannedFeedURLProtocol.self]
        )
        let viewModel = RSSFeedListViewModel(client: client, contentType: .news)
        await viewModel.load()
        let playback = PodcastPlaybackController(client: client, sessionManager: SessionManager(client: client))
        return (RSSFeedListView(viewModel: viewModel, playbackController: playback), viewModel)
    }

    private func toolbarToggle(
        _ view: RSSFeedListView, _ identifier: String
    ) throws -> InspectableView<ViewType.Toggle> {
        try view.inspect().group().toolbar().itemGroup().find(ViewType.Toggle.self, where: {
            try $0.accessibilityIdentifier() == identifier
        })
    }

    func testUnreadFilterRestartsAndSurvivesManualContinuation() async throws {
        let cap = CursorPaginationLimits.maxConsecutiveEmptyPages
        let empties = (0 ..< cap).map { _ in page(ids: [], hasMore: true) }
        let (sut, model) = await makeSut(pages: [page(ids: ["old"], hasMore: true)] + empties + [
            page(ids: ["late"], hasMore: false), page(ids: ["all"], hasMore: false)
        ])
        let toggle = try toolbarToggle(sut, "rss-feed-unread-only")
        XCTAssertEqual(try toggle.labelView().text().string(), "Unread only")
        try toggle.tap()
        await model.unreadFilterTask?.value
        XCTAssertTrue(model.items.isEmpty)
        XCTAssertNoThrow(try sut.inspect().find(button: "Load more"))
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.count, cap + 1)
        await model.loadNextPage()
        XCTAssertEqual(model.items.map(\.id), ["late"])
        try toggle.tap()
        await model.unreadFilterTask?.value
        XCTAssertEqual(model.items.map(\.id), ["all"])
        for (index, url) in CannedFeedURLProtocol.capturedURLs.enumerated() {
            let query = URLComponents(url: url, resolvingAgainstBaseURL: false)?.queryItems
            let unread = (1 ... cap + 1).contains(index)
            XCTAssertEqual(query?.first { $0.name == "read" }?.value, unread ? "false" : nil)
            XCTAssertEqual(query?.first { $0.name == "after" }?.value, unread && index > 1 ? "next" : nil)
        }
    }

    func testFullArticlesToggleShowsOnlyTheSelectedBodyAndStopsTrackingWhenClosed() async throws {
        let (sut, model) = await makeSut(pages: [page(ids: ["story"], hasMore: false)])
        let item = try XCTUnwrap(model.items.first)
        model.receiveArticles(["story": "<p>Full story</p>"], bookmarks: nil, limit: 2)
        XCTAssertThrowsError(try sut.rssFeedArticleCard(item).inspect().find(InlineArticle.self))
        try toolbarToggle(sut, "rss-feed-inline").tap()
        let article = try sut.rssFeedArticleCard(item).inspect().find(InlineArticle.self).actualView()
        XCTAssertEqual(article.html, "<p>Full story</p>")
        XCTAssertEqual(article.id, "story")
        let reader = InlineNewsReader(client: model.client, viewer: "reader")
        CannedFeedURLProtocol.handlers["/api/v1/my/identity"] = (
            PrivateUserTestFixture.identityEnvelope(id: "reader"), 200
        )
        model.reader = reader
        await reader.enable()
        XCTAssertTrue(reader.enabled)
        try toolbarToggle(sut, "rss-feed-inline").tap()
        try sut.inspect().group().callOnChange(oldValue: true, newValue: false)
        XCTAssertFalse(reader.enabled)
        XCTAssertThrowsError(try sut.rssFeedArticleCard(item).inspect().find(InlineArticle.self))
    }

    func testSignedOutHidesFilterAndGlobalFeedForwardsSelection() async throws {
        let (sut, model) = await makeSut(pages: [page(ids: [], hasMore: false)])
        let signedOut = RSSFeedListView(
            viewModel: model, playbackController: sut.playbackController, isSignedIn: false
        )
        let inline = try toolbarToggle(signedOut, "rss-feed-inline")
        XCTAssertEqual(try inline.labelView().text().string(), "Full articles")
        XCTAssertFalse(model.inlineMode)
        try inline.tap()
        XCTAssertTrue(model.inlineMode)
        XCTAssertThrowsError(try toolbarToggle(signedOut, "rss-feed-unread-only"))
        let global = RSSFeedListViewModel(client: model.client, contentType: .news, feedSource: .all)
        CannedFeedURLProtocol.handlers["/api/v1/rss-feed-items"] = (page(ids: ["new"], hasMore: false), 200)
        global.unreadOnly = true
        await global.unreadFilterTask?.value
        XCTAssertEqual(global.items.map(\.id), ["new"])
        let url = try XCTUnwrap(CannedFeedURLProtocol.capturedURLs.last)
        XCTAssertEqual(
            URLComponents(url: url, resolvingAgainstBaseURL: false)?.queryItems?.first { $0.name == "read" }?.value,
            "false"
        )
    }

    func testReturningToCachedFeedAfterViewerChangeClearsFilterAndRows() async {
        let (_, model) = await makeSut(pages: [
            page(ids: ["first"], hasMore: false), page(ids: ["private"], hasMore: false),
            page(ids: ["second"], hasMore: false), page(ids: ["public"], hasMore: false)
        ])
        let first = RSSFeedListViewModel.Viewer(isSignedIn: true, userId: "one")
        await model.load(for: first)
        model.unreadOnly = true
        await model.unreadFilterTask?.value
        await model.load(for: first)
        XCTAssertEqual(model.items.map(\.id), ["private"])
        await model.load(for: .init(isSignedIn: true, userId: "two"))
        XCTAssertFalse(model.unreadOnly)
        XCTAssertEqual(model.items.map(\.id), ["second"])
        await model.load(for: .init(isSignedIn: false, userId: nil))
        XCTAssertEqual(model.items.map(\.id), ["public"])
    }

    func testCappedEmptyPagesShowLoadMoreInsteadOfTheEmptyState() async throws {
        let cap = CursorPaginationLimits.maxConsecutiveEmptyPages
        let empties = (0 ..< cap).map { _ in page(ids: [], hasMore: true) }
        let (sut, viewModel) = await makeSut(pages: empties + [page(ids: ["late"], hasMore: false)])

        XCTAssertTrue(viewModel.hasMore)
        XCTAssertNoThrow(try sut.inspect().find(button: "Load more"))
        XCTAssertThrowsError(try sut.inspect().find(ViewType.View<EmptyStateView>.self))

        await viewModel.loadNextPage()
        XCTAssertEqual(viewModel.items.map(\.id), ["late"])
        XCTAssertThrowsError(try sut.inspect().find(button: "Load more"))
    }

    func testTrueEmptyFeedShowsTheEmptyStateWithoutLoadMore() async throws {
        let (sut, viewModel) = await makeSut(pages: [page(ids: [], hasMore: false)])

        XCTAssertFalse(viewModel.hasMore)
        XCTAssertNoThrow(try sut.inspect().find(ViewType.View<EmptyStateView>.self))
        XCTAssertThrowsError(try sut.inspect().find(button: "Load more"))
    }

    func testLoadedListKeepsPaginationControlWhileMoreRemain() async throws {
        let (sut, _) = await makeSut(pages: [page(ids: ["a1"], hasMore: true)])

        XCTAssertNoThrow(try sut.inspect().find(ViewType.View<HybridPaginationControl>.self))
    }
}
