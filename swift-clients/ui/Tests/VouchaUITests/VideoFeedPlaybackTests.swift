import Foundation
import ViewInspector
import VouchaAPI
import VouchaAuth
import VouchaCore
@testable import VouchaFeatures
import XCTest

@MainActor
final class VideoFeedPlaybackTests: XCTestCase {
    private static let sources = [
        ("youtube", #""player_url":"https://www.youtube-nocookie.com/embed/video-1""#),
        ("vimeo", #""player_url":"https://player.vimeo.com/video/123""#),
        (
            "peertube",
            #""player_url":"https://video.blender.org/videos/embed/9c9de5e8-0a1e-484a-b099-e80766180a6d?p2p=0""#
        ),
        ("mp4", #""mp4_url":"https://cdn.twit.tv/episode.mp4""#),
        ("outbound", #""title":"Outbound only""#)
    ]

    override func setUp() {
        super.setUp()
        CannedFeedURLProtocol.reset()
    }

    override func tearDown() {
        CannedFeedURLProtocol.reset()
        super.tearDown()
    }

    func testVideoFeedsFollowTheCursorAndKeepEveryItem() async throws {
        for (feedSource, path) in [
            (FeedSource.your, "/api/v1/feeds/rss_feed_items/any"),
            (FeedSource.all, "/api/v1/rss-feed-items")
        ] {
            CannedFeedURLProtocol.reset()
            CannedFeedURLProtocol.queuedHandlers[path] = [
                (page(Array(Self.sources.prefix(2)), cursor: "next"), 200, 0),
                (page(Array(Self.sources.dropFirst(2)), cursor: nil), 200, 0)
            ]
            let viewModel = RSSFeedListViewModel(client: makeClient(), contentType: .video, feedSource: feedSource)

            await viewModel.load()
            await viewModel.loadNextPage()

            XCTAssertEqual(viewModel.items.map(\.id), Self.sources.map(\.0))
            XCTAssertFalse(viewModel.hasMore)
            let queries = CannedFeedURLProtocol.capturedURLs
                .filter { $0.path == path }
                .map { URLComponents(url: $0, resolvingAgainstBaseURL: false)?.queryItems ?? [] }
            XCTAssertEqual(queries.count, 2)
            XCTAssertTrue(queries.allSatisfy { $0.contains(URLQueryItem(name: "media_type", value: "video")) })
            XCTAssertEqual(queries.last?.first { $0.name == "after" }?.value, "next")

            let client = makeClient()
            let sut = RSSFeedListView(
                viewModel: viewModel,
                playbackController: PodcastPlaybackController(
                    client: client,
                    sessionManager: SessionManager(client: client)
                )
            )
            XCTAssertEqual(
                try sut.inspect().findAll(ViewType.Button.self) { try $0.labelView().text().string() == "Play video" }
                    .count,
                4
            )
            XCTAssertNoThrow(try sut.inspect().find(text: "Outbound only"))
        }
    }

    func testPersonalizedVideosRouteSendsMediaTypeAndFollowsTheCursor() async throws {
        let path = "/api/v1/feeds/rss_feed_items/any"
        CannedFeedURLProtocol.queuedHandlers[path] = [
            (page(Array(Self.sources.prefix(2)), cursor: "next"), 200, 0),
            (page(Array(Self.sources.dropFirst(2)), cursor: nil), 200, 0)
        ]
        let entry = try XCTUnwrap(NativeRouteCatalog.includedEntries.first {
            $0.destinationIdentifier == .feedVideos
        })
        let viewModel = NativeRouteSurfaceViewModel(entry: entry, client: makeClient())

        await viewModel.load()
        await viewModel.loadMoreForwardRows()

        XCTAssertEqual(viewModel.rows.count, Self.sources.count)
        let queries = CannedFeedURLProtocol.capturedURLs
            .filter { $0.path == path }
            .map { URLComponents(url: $0, resolvingAgainstBaseURL: false)?.queryItems ?? [] }
        XCTAssertEqual(queries.count, 2)
        XCTAssertTrue(queries.allSatisfy { $0.contains(URLQueryItem(name: "media_type", value: "video")) })
        XCTAssertEqual(queries.last?.first { $0.name == "after" }?.value, "next")
    }

    private func makeClient() -> APIClient {
        APIClient(
            config: AppConfig(baseURL: URL(string: "http://localhost:2999")!, turnstileSiteKey: "test-site-key"),
            cookieStorage: HTTPCookieStorage(),
            protocolClasses: [CannedFeedURLProtocol.self]
        )
    }

    private func page(_ sources: [(String, String)], cursor: String?) -> Data {
        let results = sources.map { #"{"id":"\#($0.0)","entity_id":"\#($0.0)"}"# }.joined(separator: ",")
        let items = sources.map { id, _ in
            #""\#(id)":{"id":"\#(id)","rss_feed_id":"feed-1","title":"Item \#(id)","media_type":"video"}"#
        }.joined(separator: ",")
        let embeds = sources.map { id, fields in
            #""\#(id)":{"source_url":"https://example.com/\#(id)",\#(fields)}"#
        }.joined(separator: ",")
        let end = cursor.map { "\"\($0)\"" } ?? "null"
        return Data(
            #"""
            {"results":[\#(results)],"page_info":{"has_next_page":\#(cursor != nil),"end_cursor":\#(end)},
             "rss_feed_items":{\#(items)},"rss_feed_item_embeds":{\#(embeds)}}
            """#.utf8
        )
    }
}
