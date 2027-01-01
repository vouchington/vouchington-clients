import Foundation
import ViewInspector
@testable import VouchaAPI
@testable import VouchaFeatures
import VouchaLocalization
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
        XCTAssertEqual(state.refusal?.reason, .message(.extractedMyFediverseFollowingSaveFailed))
        serveIdentity()
        await state.open()
        XCTAssertTrue(state.isRead)
        XCTAssertNil(state.refusal)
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

    func testThrottledAutomaticMarkShowsLocalizedDeadlineAndLeavesArticleIntact() async throws {
        serveIdentity()
        let model = try await load(viewer: "user-abc")
        let state = try XCTUnwrap(model.articleReadBookmark)
        let screen = NativeFocusedRssFeedItemSurface(
            viewModel: model, playbackController: nil, currentUserId: "user-abc"
        )
        let refusal = Data(#"{"error":{"code":"STAFF_MFA_REQUIRED","message":"private detail"}}"#.utf8)
        CannedFeedURLProtocol.handlers[bookmarkPath] = (refusal, 429)
        CannedFeedURLProtocol.setResponseHeaders(["Retry-After": "120"], path: bookmarkPath)
        await state.open()
        XCTAssertFalse(state.isRead)
        XCTAssertEqual(state.refusal?.reason, .message(.sharedRateLimitRetryLater))
        let deadline = try XCTUnwrap(state.refusal?.retryAt)
        let locale = Locale(identifier: "en")
        let wait = UiMessages.date(deadline, time: .standard, locale: locale, timeZone: .current)
        let retry = UiMessages.string(.sharedContributionRetryAt, parameters: ["wait": wait], locale: locale)
        XCTAssertNoThrow(try screen.inspect().find(text: retry))
        XCTAssertThrowsError(try screen.inspect().find(text: "private detail"))
        XCTAssertEqual(model.focusedRssFeedItem?.id, id)
        XCTAssertTrue(model.focusedRssFeedItemBookmarks["save"] == true)

        serveIdentity()
        await state.open()
        XCTAssertTrue(state.isRead)
        XCTAssertNil(state.refusal?.retryAt)
        CannedFeedURLProtocol.setResponseHeaders([:], path: bookmarkPath)
        CannedFeedURLProtocol.handlers[bookmarkPath] = (refusal, 403)
        await state.markUnread()
        XCTAssertEqual(state.refusal?.reason, .message(.sharedStaffMfaBannerBody))
        XCTAssertNil(state.refusal?.retryAt)
        XCTAssertTrue(state.isRead)
        XCTAssertNoThrow(try screen.inspect().find(button: "Mark unread"))
        XCTAssertEqual(methods, ["PUT", "PUT", "DELETE"])
    }

    func testInvalidDeadlineGivesSafeWarningAndLateRefusalCannotUpdateNewViewer() async throws {
        serveIdentity()
        let client = try makeClient()
        let state = ArticleReadBookmark(client: client, viewerId: "user-abc", itemId: id, isRead: true)
        await state.open()
        CannedFeedURLProtocol.handlers[bookmarkPath] = (Data("private invalid response".utf8), 429)
        CannedFeedURLProtocol.setResponseHeaders(["Retry-After": "invalid"], path: bookmarkPath)
        await state.markUnread()
        XCTAssertEqual(state.refusal?.reason, .message(.sharedRateLimitRetryLater))
        XCTAssertNil(state.refusal?.retryAt)
        XCTAssertTrue(state.isRead)

        CannedFeedURLProtocol.suspendResponse(path: bookmarkPath)
        let request = Task { await state.markUnread() }
        let started = await CannedFeedURLProtocol.waitForSuspendedResponse(path: bookmarkPath)
        XCTAssertTrue(started)
        _ = client.fenceSessionRequests()
        CannedFeedURLProtocol.releaseResponse(path: bookmarkPath)
        await request.value
        XCTAssertNil(state.refusal)
        XCTAssertNil(state.refusal?.retryAt)
        XCTAssertTrue(state.isRead)
    }

    func testOfflineAndMalformedSavesKeepTheConfirmedReadWithGenericCopy() async throws {
        serveIdentity()
        let state = try ArticleReadBookmark(client: makeClient(), viewerId: "user-abc", itemId: id, isRead: true)
        await state.open()
        CannedFeedURLProtocol.errors[bookmarkPath] = URLError(.notConnectedToInternet)
        await state.markUnread()
        XCTAssertTrue(state.isRead)
        XCTAssertEqual(state.refusal?.reason, .message(.extractedMyFediverseFollowingSaveFailed))
        CannedFeedURLProtocol.errors[bookmarkPath] = nil
        CannedFeedURLProtocol.handlers[bookmarkPath] = (Data("untrusted".utf8), 200)
        await state.markUnread()
        XCTAssertTrue(state.isRead)
        XCTAssertEqual(state.refusal?.reason, .message(.extractedMyFediverseFollowingSaveFailed))
        XCTAssertNil(state.refusal?.retryAt)
    }

    func testManualUnreadSurfacesOnlyTheReaderFacingReason() async throws {
        serveIdentity()
        let model = try await load(viewer: "user-abc")
        let state = try XCTUnwrap(model.articleReadBookmark)
        await state.open()
        let screen = NativeFocusedRssFeedItemSurface(
            viewModel: model, playbackController: nil, currentUserId: "user-abc"
        )
        let body = Data(#"{"error":{"user_error_text":" Check your plan. ","message":"private"}}"#.utf8)
        CannedFeedURLProtocol.handlers[bookmarkPath] = (body, 403)
        await state.markUnread()
        XCTAssertTrue(state.isRead)
        XCTAssertNoThrow(try screen.inspect().find(text: "Check your plan."))
        XCTAssertThrowsError(try screen.inspect().find(text: "private"))
        serveIdentity()
        await state.markUnread()
        XCTAssertNil(state.refusal)
        XCTAssertFalse(state.isRead)
    }

    func testFailedDeleteRetainsReadAndRetiredSessionCannotWrite() async throws {
        serveIdentity()
        let client = try makeClient()
        let state = ArticleReadBookmark(client: client, viewerId: "user-abc", itemId: id, isRead: true)
        await state.open()
        CannedFeedURLProtocol.handlers[bookmarkPath] = (Data("{}".utf8), 403)
        await state.markUnread()
        XCTAssertEqual(state.refusal?.reason, .message(.extractedMyFediverseFollowingSaveFailed))
        XCTAssertTrue(state.isRead)
        _ = client.fenceSessionRequests()
        await state.markUnread()
        XCTAssertEqual(methods, ["DELETE"])
    }
}
