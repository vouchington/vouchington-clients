import Foundation
@testable import VouchaFeatures
import VouchaModels
import XCTest

@MainActor
final class FollowedListFeedTests: NativeRouteSurfaceViewModelTestCase {
    private let path = "/api/v1/lists/feed"
    private let unread = "/api/v1/bookmarks/rss_feed_item/item-1/read"

    private func makeFeed() throws -> FollowedListFeed {
        CannedFeedURLProtocol.handlers["/api/v1/my/identity"] = (PrivateUserTestFixture.identityEnvelope(), 200)
        return try FollowedListFeed(session: ListFollowSession(client: makeClient(), viewerId: "user-1"))
    }

    func testFeedContinuesPastHiddenItemsAndMarksUnreadOnlyAfterSuccess() async throws {
        let feed = try makeFeed()
        let data = ApiFixtureLoader.data("native.followed-list-feed.default")
        var hidden = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
        hidden["bookmarks"] = ["item-1": ["hide": true]]
        hidden["page_info"] = ["has_next_page": true, "end_cursor": "opaque/&"]
        CannedFeedURLProtocol.queuedHandlers[path] = try [
            (JSONSerialization.data(withJSONObject: hidden), 200, 0), (data, 200, 0)
        ]
        await feed.reload()
        let url = try XCTUnwrap(CannedFeedURLProtocol.capturedURLs.last)
        XCTAssertEqual(URLComponents(url: url, resolvingAgainstBaseURL: false)?.queryItems?.last?.value, "opaque/&")
        let row = try XCTUnwrap(feed.pages.items.first)
        XCTAssertEqual(feed.pages.items.count, 1)
        XCTAssertEqual(row.entry.listName, "Reading")
        XCTAssertTrue(row.read)
        XCTAssertFalse(feed.pages.hasMore)
        guard case let .article(article) = row.content else { return XCTFail("Missing article") }
        XCTAssertEqual(article.data?.title, "Saved article")
        CannedFeedURLProtocol.handlers[unread] = (Data(), 500)
        await feed.markUnread(row)
        XCTAssertTrue(feed.failures.contains(row.entry.entityId))
        XCTAssertEqual(feed.pages.items.first?.read, true)
        CannedFeedURLProtocol.handlers[unread] = (Data(), 204)
        await feed.markUnread(row)
        XCTAssertEqual(CannedFeedURLProtocol.capturedRequests.last?.method, "DELETE")
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.last?.path, unread)
        XCTAssertTrue(feed.failures.isEmpty)
        XCTAssertEqual(feed.pages.items.first?.read, false)
    }

    func testUnreadRequiresSameViewerAndReloadRecoversFromFailure() async throws {
        let feed = try makeFeed()
        CannedFeedURLProtocol.handlers[path] = (Data(), 500)
        await feed.reload()
        XCTAssertNotNil(feed.pages.lastError)
        CannedFeedURLProtocol.handlers[path] = (ApiFixtureLoader.data("native.followed-list-feed.default"), 200)
        await feed.loadMore()
        let row = try XCTUnwrap(feed.pages.items.first)
        CannedFeedURLProtocol.handlers["/api/v1/my/identity"] = (
            PrivateUserTestFixture.identityEnvelope(id: "other"),
            200
        )
        await feed.markUnread(row)
        XCTAssertFalse(CannedFeedURLProtocol.capturedURLs.contains { $0.path == unread })
        XCTAssertEqual(feed.pages.items.first?.read, true)
    }
}
