import Foundation
import ViewInspector
@testable import VouchaAPI
@testable import VouchaFeatures
import XCTest

@MainActor
final class ArticleReadBookmarkTests: NativeRouteSurfaceViewModelTestCase {
    private let id = "00000000-0000-7000-8000-000000007886"
    private var bookmarkPath: String {
        "/api/v1/bookmarks/rss_feed_item/\(id)/read"
    }

    private var methods: [String] {
        CannedFeedURLProtocol.capturedRequests.filter { $0.url.path == bookmarkPath }.map(\.method)
    }

    private func serveIdentity() {
        CannedFeedURLProtocol.handlers["/api/v1/my/identity"] = (
            ApiFixtureLoader.data("swift.my.identity.default"),
            200
        )
        CannedFeedURLProtocol.handlers[bookmarkPath] = (Data("{}".utf8), 200)
    }

    private func load(
        viewer: String?,
        hidden: Bool = false,
        path: String = "/news",
        mediaType: String? = nil
    ) async throws -> NativeRouteSurfaceViewModel {
        let route = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: path))
        let model = try NativeRouteSurfaceViewModel(
            entry: route.entry, client: makeClient(), routeMatch: route.match,
            routeQuery: "rss_item=\(id)", isSignedIn: viewer != nil, currentUserId: viewer
        )
        let fixture = ApiFixtureLoader.data("native.rss-feed-item.detail.default")
        var json = try XCTUnwrap(JSONSerialization.jsonObject(with: fixture) as? [String: Any])
        if mediaType != "video" {
            var item = try XCTUnwrap(json["rss_feed_item"] as? [String: Any])
            item["media_type"] = mediaType
            json["rss_feed_item"] = item
            json["rss_feed_item_embeds"] = nil
        }
        if hidden {
            json["bookmarks"] = [id: ["hide": true]]
        }
        let data = try JSONSerialization.data(withJSONObject: json)
        CannedFeedURLProtocol.handlers["/api/v1/rss-feed-items/\(id)"] = (data, 200)
        await model.load()
        await settleProductSignals(model)
        return model
    }

    func testOnlyOpenMarksReadAndAnExplicitUnreadSurvivesRedisplay() async throws {
        serveIdentity()
        let model = try await load(viewer: "user-abc")
        let state = try XCTUnwrap(model.articleReadBookmark)
        XCTAssertTrue(methods.isEmpty)
        let screen = NativeFocusedRssFeedItemSurface(
            viewModel: model,
            playbackController: nil,
            currentUserId: "user-abc"
        )
        try await screen.inspect().find(ViewType.VStack.self).callTask(id: Optional(ObjectIdentifier(state)))
        XCTAssertNoThrow(try screen.inspect().find(button: "Mark unread"))
        let other = NativeFocusedRssFeedItemSurface(viewModel: model, playbackController: nil, currentUserId: "other")
        XCTAssertThrowsError(try other.inspect().find(button: "Mark unread"))
        try screen.inspect().find(button: "Mark unread").tap()
        await state.unreadTask?.value
        await state.open()
        XCTAssertEqual(methods, ["PUT", "DELETE"])
        XCTAssertThrowsError(try screen.inspect().find(button: "Mark unread"))
        XCTAssertEqual(model.focusedRssFeedItem?.id, id)
        XCTAssertTrue(model.focusedRssFeedItemBookmarks["save"] == true)
    }

    func testIdentityFailureCanRecoverOnRedisplayWithoutRepeatingTheMark() async throws {
        let state = try ArticleReadBookmark(client: makeClient(), viewerId: "user-abc", itemId: id, isRead: false)
        CannedFeedURLProtocol.handlers["/api/v1/my/identity"] = (Data("{}".utf8), 503)
        await state.open()
        XCTAssertFalse(state.canEdit)
        XCTAssertTrue(methods.isEmpty)

        serveIdentity()
        await state.open()
        await state.open()
        XCTAssertTrue(state.canEdit)
        XCTAssertTrue(state.isRead)
        XCTAssertEqual(methods, ["PUT"])
    }

    func testCancelledIdentityCheckCanRecoverTheUnreadActionOnRedisplay() async throws {
        serveIdentity()
        let state = try ArticleReadBookmark(client: makeClient(), viewerId: "user-abc", itemId: id, isRead: true)
        let attempt = Task { await state.open() }
        attempt.cancel()
        await attempt.value
        XCTAssertFalse(state.canEdit)
        await state.open()
        XCTAssertTrue(state.canEdit)
        await state.markUnread()
        XCTAssertEqual(methods, ["DELETE"])
    }

    func testSharedMediaOnNewsRouteDoesNotMarkAnArticleRead() async throws {
        serveIdentity()
        for kind in ["audio", "video"] {
            let model = try await load(viewer: "user-abc", mediaType: kind)
            XCTAssertEqual(model.focusedRssFeedItem?.normalizedMediaType, kind)
            XCTAssertNil(model.articleReadBookmark)
            await model.articleReadBookmark?.open()
        }
        XCTAssertTrue(methods.isEmpty)
    }

    func testMediaDetailRoutesDoNotAutomaticallyMarkAnArticleRead() async throws {
        serveIdentity()
        for path in ["/podcast-episodes", "/videos"] {
            let model = try await load(viewer: "user-abc", path: path)
            XCTAssertEqual(model.focusedRssFeedItem?.id, id)
            XCTAssertNil(model.articleReadBookmark)
        }
        XCTAssertTrue(methods.isEmpty)
    }

    func testFailedAutomaticMarkRetriesOnReturnButManualUnreadSticks() async throws {
        serveIdentity()
        let state = try ArticleReadBookmark(client: makeClient(), viewerId: "user-abc", itemId: id, isRead: false)
        CannedFeedURLProtocol.handlers[bookmarkPath] = (Data("{}".utf8), 503)
        await state.open()
        XCTAssertFalse(state.isRead)
        XCTAssertTrue(state.failed)
        serveIdentity()
        await state.open()
        XCTAssertTrue(state.isRead)
        XCTAssertFalse(state.failed)
        await state.markUnread()
        await state.open()
        XCTAssertFalse(state.isRead)
        XCTAssertEqual(methods, ["PUT", "PUT", "DELETE"])
    }

    func testHiddenAndAnonymousArticlesHaveNoAction() async throws {
        let hidden = try await load(viewer: "user-abc", hidden: true)
        XCTAssertNil(hidden.articleReadBookmark)
        let anonymous = try await load(viewer: nil)
        XCTAssertNil(anonymous.articleReadBookmark)
        XCTAssertTrue(methods.isEmpty)
    }

    func testAnotherViewerAndSuspensionPreventAutomaticMarks() async throws {
        serveIdentity()
        let client = try makeClient()
        let other = ArticleReadBookmark(client: client, viewerId: "other", itemId: id, isRead: false)
        await other.open()
        let data = ApiFixtureLoader.data("swift.my.identity.default")
        var json = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
        var identity = try XCTUnwrap(json["identity"] as? [String: Any])
        identity["suspended_at"] = "2026-01-01T00:00:00Z"
        json["identity"] = identity
        CannedFeedURLProtocol.handlers["/api/v1/my/identity"] = try (JSONSerialization.data(withJSONObject: json), 200)
        let suspended = ArticleReadBookmark(client: client, viewerId: "user-abc", itemId: id, isRead: false)
        await suspended.open()
        XCTAssertFalse(other.canEdit)
        XCTAssertFalse(suspended.canEdit)
        XCTAssertTrue(methods.isEmpty)
    }

    func testFailedDeleteRetainsReadAndRetiredSessionCannotWrite() async throws {
        serveIdentity()
        let client = try makeClient()
        let state = ArticleReadBookmark(client: client, viewerId: "user-abc", itemId: id, isRead: true)
        await state.open()
        CannedFeedURLProtocol.handlers[bookmarkPath] = (Data("{}".utf8), 403)
        await state.markUnread()
        XCTAssertTrue(state.failed)
        XCTAssertTrue(state.isRead)
        _ = client.fenceSessionRequests()
        await state.markUnread()
        XCTAssertEqual(methods, ["DELETE"])
    }
}
