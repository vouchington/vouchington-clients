import Foundation
import ViewInspector
@testable import VouchaFeatures
import VouchaLocalization
import VouchaModels
import XCTest

@MainActor
final class CommunityNewsTests: NativeRouteSurfaceViewModelTestCase {
    private let identity = "/api/v1/my/identity"
    private let bookmarks = "/api/v1/bookmarks/community/group"

    func testNewsScopeUsesCommunityFeedThroughPaginationAndResetsOnAccountChange() async throws {
        let model = try RSSFeedListViewModel(client: makeClient(), contentType: .news)
        let limits = "/api/v1/content-limits"
        CannedFeedURLProtocol.handlers[limits] = (ApiFixtureLoader.data("native.content-limits.default"), 200)
        let following = "/api/v1/feeds/rss_feed_items/any"
        let communities = "/api/v1/feeds/rss_feed_items/follow_communities"
        let data = ApiFixtureLoader.data("native.rss-feed-items.hacker-news.list")
        CannedFeedURLProtocol.handlers[following] = (data, 200)
        var page = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
        page["page_info"] = ["has_next_page": true, "end_cursor": "next"]
        page["results"] = []
        CannedFeedURLProtocol.queuedHandlers[communities] = try [
            (JSONSerialization.data(withJSONObject: page), 200, 0), (data, 200, 0)
        ]
        await model.load(for: .signedIn(userId: "first"))
        await model.selectNewsScope(.communities)
        await model.selectNewsScope(.communities)
        XCTAssertFalse(model.items.isEmpty)
        XCTAssertEqual(
            CannedFeedURLProtocol.capturedURLs.map(\.path),
            [limits, following, limits, communities, communities]
        )
        XCTAssertTrue(CannedFeedURLProtocol.capturedURLs.last?.query?.contains("after=next") == true)
        await model.load(for: .signedIn(userId: "second"))
        XCTAssertEqual(model.newsScope, .following)
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.last?.path, following)
    }

    func testNewsSelectionIsUnavailableForOtherFeeds() async throws {
        for (type, source) in [(ContentType.news, FeedSource.all), (.podcast, .your), (.video, .your)] {
            let model = try RSSFeedListViewModel(client: makeClient(), contentType: type, feedSource: source)
            model.viewer = .signedIn(userId: "user-1")
            await model.selectNewsScope(.communities)
            XCTAssertEqual(model.newsScope, .following)
        }
        XCTAssertTrue(CannedFeedURLProtocol.capturedURLs.isEmpty)
    }

    func testFollowingAndMutingAreIndependentOfMembership() async throws {
        for (kind, off, on) in [
            (CommunityListType.follow, "Follow community news", "Following community news"),
            (.mute, "Mute community news", "Community news muted")
        ] {
            CannedFeedURLProtocol.reset()
            CannedFeedURLProtocol.handlers[identity] = (PrivateUserTestFixture.identityEnvelope(), 200)
            CannedFeedURLProtocol.handlers[bookmarks] = (Data(#"{"bookmarks":{}}"#.utf8), 200)
            let path = bookmarks + "/proxy_" + kind.rawValue
            CannedFeedURLProtocol.handlers[path] = (Data(), 204)
            let model = try CommunityNewsBookmark(client: makeClient(), viewer: "user-1", id: "group", kind: kind)
            let button = CommunityNewsButton(model: model)
            await model.load()
            XCTAssertNoThrow(try button.inspect().find(button: off))
            await model.toggle()
            XCTAssertNoThrow(try button.inspect().find(button: on))
            await model.toggle()
            XCTAssertEqual(model.active, false)
            XCTAssertEqual(CannedFeedURLProtocol.capturedRequests.map(\.method), [
                "GET", "GET", "GET", "PUT", "GET", "DELETE"
            ])
            XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.map(\.path), [
                identity, bookmarks, identity, path, identity, path
            ])
        }
    }

    func testChangedViewerCannotWriteTheOldCommunityBookmark() async throws {
        CannedFeedURLProtocol.handlers[identity] = (PrivateUserTestFixture.identityEnvelope(), 200)
        CannedFeedURLProtocol.handlers[bookmarks] = (Data(#"{"bookmarks":{"proxy_mute":true}}"#.utf8), 200)
        let model = try CommunityNewsBookmark(client: makeClient(), viewer: "user-1", id: "group", kind: .mute)
        await model.load()
        XCTAssertEqual(model.active, true)
        CannedFeedURLProtocol.handlers[identity] = (PrivateUserTestFixture.identityEnvelope(id: "other"), 200)
        await model.toggle()
        XCTAssertNil(model.active)
        XCTAssertTrue(model.failed)
        XCTAssertEqual(CannedFeedURLProtocol.capturedRequests.map(\.method), ["GET", "GET", "GET"])
    }
}
