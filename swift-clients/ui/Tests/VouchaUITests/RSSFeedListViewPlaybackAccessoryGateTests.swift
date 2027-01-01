import Foundation
import ViewInspector
@testable import VouchaAPI
@testable import VouchaAuth
@testable import VouchaCore
@testable import VouchaFeatures
import VouchaModels
import XCTest

@MainActor
final class RSSFeedListViewPlaybackAccessoryGateTests: XCTestCase {
    private let apiBaseURL = URL(string: "http://localhost:2999")!

    override func setUp() {
        super.setUp()
        CannedFeedURLProtocol.handlers = [:]
        CannedFeedURLProtocol.queuedHandlers = [:]
        CannedFeedURLProtocol.capturedURLs = []
        CannedFeedURLProtocol.capturedMethods = []
        CannedFeedURLProtocol.capturedBodies = []
    }

    private func makeClient() -> APIClient {
        APIClient(
            config: AppConfig(baseURL: apiBaseURL, turnstileSiteKey: "test-site-key"),
            cookieStorage: HTTPCookieStorage(),
            protocolClasses: [CannedFeedURLProtocol.self]
        )
    }

    private func makePlaybackController() -> PodcastPlaybackController {
        let client = makeClient()
        return PodcastPlaybackController(
            client: client,
            sessionManager: SessionManager(client: client)
        )
    }

    private func makeFeedPage(mediaType: String) -> Data {
        Data("""
        {
          "results":[{"id":"item-1","entity_id":"item-1"}],
          "page_info":{"has_next_page":false,"end_cursor":null},
          "rss_feed_items":{
            "item-1":{
              "id":"item-1",
              "rss_feed_id":"feed-1",
              "title":"Item item-1",
              "link":"https://example.com/item-1",
              "published_at":"2026-01-01T00:00:00Z",
              "creator":"Author",
              "categories":[],
              "media_content":{
                "url":"https://example.com/item-1.\(mediaType == "audio" ? "mp3" : "mp4")",
                "type":"\(mediaType == "audio" ? "audio/mpeg" : "video/mp4")",
                "medium":"\(mediaType)",
                "duration":600
              }
            }
          },
          "rss_feed_item_thumbnail_url":{},
          "rss_feed_item_elections":{},
          "election_votes":{}
        }
        """.utf8)
    }

    private func makeViewModel(contentType: ContentType) async -> RSSFeedListViewModel {
        let mediaType = switch contentType {
        case .news, .podcast:
            "audio"
        case .video:
            "video"
        }
        CannedFeedURLProtocol.handlers["/api/v1/feeds/rss_feed_items/any"] = (
            makeFeedPage(mediaType: mediaType),
            200
        )
        let vm = RSSFeedListViewModel(client: makeClient(), contentType: contentType)
        await vm.load()
        return vm
    }

    func testNewsShareKeepsTheNoteOnItsOwnDelivery() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/feeds/rss_feed_items/any"] = (Data(#"""
        {
          "results": [
            {"id":"share","entity_id":"item","delivery_type":"share","shared_by_id":"user","note":"For you"},
            {"id":"direct","entity_id":"item","delivery_type":"direct","shared_by_id":"user","note":"Ignore"},
            {"id":"other","entity_id":"item","delivery_type":"share","shared_by_id":"missing","note":"Withheld"}
          ],
          "users":{"user":{"id":"user","username":"friend"}},
          "page_info":{"has_next_page":false,"end_cursor":null},
          "rss_feed_items":{"item":{"id":"item","rss_feed_id":"feed","title":"Article"}}
        }
        """#.utf8), 200)
        let model = RSSFeedListViewModel(client: makeClient(), contentType: .news)
        await model.load()
        XCTAssertEqual(model.feedRows.map { $0.share?.note }, ["For you", nil, nil])
        let view = RSSFeedListView(viewModel: model, playbackController: makePlaybackController())
        XCTAssertNoThrow(try view.inspect().find(text: "Shared by friend"))
        XCTAssertNoThrow(try view.inspect().find(text: "For you"))
        XCTAssertThrowsError(try view.inspect().find(text: "Withheld"))
    }

    func testNewsFeedHidesPlaybackAccessoryForPlayableMediaItems() async throws {
        let viewModel = await makeViewModel(contentType: .news)
        let sut = RSSFeedListView(
            viewModel: viewModel,
            playbackController: makePlaybackController()
        )

        XCTAssertThrowsError(try sut.inspect().find(button: "Play"))
    }

    func testPodcastFeedShowsPlaybackAccessoryForPlayableMediaItems() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/feeds/rss_feed_items/any"] = (
            ApiFixtureLoader.data("swift.integration.rss-feed-items.audio"), 200
        )
        let viewModel = RSSFeedListViewModel(client: makeClient(), contentType: .podcast)
        await viewModel.load()
        let item = try XCTUnwrap(viewModel.feedRows.first?.item)
        XCTAssertEqual(item.playbackKind, .audio(url: "https://example.com/podcast-ep-1.mp3"))
        XCTAssertEqual(item.durationSeconds, 1_830)
        let controller = makePlaybackController()
        let sut = RSSFeedListView(viewModel: viewModel, playbackController: controller)

        XCTAssertNoThrow(try sut.inspect().find(button: "Play"))
        await controller.togglePlayback(for: item)
        defer { controller.pause() }
        XCTAssertTrue(controller.isPlaying)
        XCTAssertEqual(controller.currentItem?.id, "episode-1")
        XCTAssertNoThrow(try PodcastMiniPlayerView(controller: controller).inspect().find(text: "30:30"))
    }

    func testApprovedEmbedSuppressesUnavailableAccessoryAndShowsProviderActions() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/feeds/rss_feed_items/any"] = (Data(#"""
        { "results": [{ "id": "item-1", "entity_id": "item-1" }],
          "page_info": { "has_next_page": false, "end_cursor": null },
          "rss_feed_items": { "item-1": { "id": "item-1", "rss_feed_id": "feed-1", "title": "Embed video", "link": "https://example.com/item-1", "media_type": "video", "video_id": "video-1", "video_platform": "youtube" } },
          "rss_feed_item_embeds": { "item-1": { "source_url": "https://example.com/item-1", "player_url": "https://www.youtube-nocookie.com/embed/video-1" } } }
        """#.utf8), 200)
        let viewModel = RSSFeedListViewModel(client: makeClient(), contentType: .video)
        await viewModel.load()
        let sut = RSSFeedListView(viewModel: viewModel, playbackController: makePlaybackController())

        XCTAssertNoThrow(try sut.inspect().find(button: "Play video"))
        XCTAssertNoThrow(try sut.inspect().find(text: "Open source"))
        XCTAssertThrowsError(try sut.inspect().find(text: "Video unavailable"))
    }

    func testApprovedEmbedDoesNotSuppressAudioPlaybackAccessory() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/feeds/rss_feed_items/any"] = (
            feedPageWithApprovedEmbed(mediaType: "audio"),
            200
        )
        let viewModel = RSSFeedListViewModel(client: makeClient(), contentType: .podcast)
        await viewModel.load()
        let sut = RSSFeedListView(viewModel: viewModel, playbackController: makePlaybackController())

        XCTAssertNoThrow(try sut.inspect().find(button: "Play"))
        XCTAssertNoThrow(try sut.inspect().find(ViewType.View<RSSFeedPlaybackAccessoryView>.self))
        XCTAssertNoThrow(try sut.inspect().find(button: "Play video"))
    }

    func testApprovedEmbedReplacesTheAccessoryForEnclosureVideo() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/feeds/rss_feed_items/any"] = (
            feedPageWithApprovedEmbed(mediaType: "video"),
            200
        )
        let viewModel = RSSFeedListViewModel(client: makeClient(), contentType: .video)
        await viewModel.load()
        let sut = RSSFeedListView(viewModel: viewModel, playbackController: makePlaybackController())

        XCTAssertThrowsError(try sut.inspect().find(ViewType.View<RSSFeedPlaybackAccessoryView>.self))
        XCTAssertNoThrow(try sut.inspect().find(button: "Play video"))
    }

    private func feedPageWithApprovedEmbed(mediaType: String) -> Data {
        let isAudio = mediaType == "audio"
        let extensionName = isAudio ? "mp3" : "mp4"
        let mimeType = isAudio ? "audio/mpeg" : "video/mp4"
        return Data("""
        { "results": [{ "id": "item-1", "entity_id": "item-1" }],
          "page_info": { "has_next_page": false, "end_cursor": null },
          "rss_feed_items": {
            "item-1": {
              "id": "item-1", "rss_feed_id": "feed-1", "title": "Playable media",
              "link": "https://example.com/item-1",
              "media_content": {
                "url": "https://example.com/item-1.\(extensionName)", "type": "\(mimeType)",
                "medium": "\(mediaType)"
              }
            }
          },
          "rss_feed_item_embeds": { "item-1": { "source_url": "https://example.com/item-1", "player_url": "https://www.youtube-nocookie.com/embed/video-1" } } }
        """.utf8)
    }
}
