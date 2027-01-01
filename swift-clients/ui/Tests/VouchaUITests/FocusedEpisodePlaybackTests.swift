import Foundation
@testable import VouchaFeatures
import XCTest

@MainActor
final class FocusedEpisodePlaybackTests: NativeRouteSurfaceViewModelTestCase {
    func testPlaybackMatchesReturnedArticleWhenRouteUsesUppercaseUUID() async throws {
        let id = "70000000-0000-7000-8000-00000000abcd"
        let requested = id.uppercased()
        let route = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/podcast-episodes"))
        let model = try NativeRouteSurfaceViewModel(
            entry: route.entry, client: makeClient(), routeMatch: route.match,
            routeQuery: "rss_item=\(requested)", isSignedIn: false
        )
        let audio = "https://example.com/episode.mp3"
        let detail = """
        {
          "rss_feed_item": {"id":"\(id)", "rss_feed_id":"feed-1", "title":"Episode", "media_type":"audio"},
          "rss_feed_item_embeds": {"\(id)": {"enclosure_url":"\(audio)", "duration_seconds":123}}
        }
        """
        CannedFeedURLProtocol.handlers["/api/v1/rss-feed-items/\(requested)"] = (Data(detail.utf8), 200)
        await model.load()
        let item = try XCTUnwrap(model.focusedRssFeedItem)
        XCTAssertEqual(item.id, id)
        XCTAssertEqual(item.playbackKind, .audio(url: audio))
        XCTAssertEqual(item.durationSeconds, 123)
    }
}
