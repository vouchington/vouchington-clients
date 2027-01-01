import Foundation
import ViewInspector
@testable import VouchaFeatures
@testable import VouchaModels
import XCTest

@MainActor
final class RSSFeedPlaybackAccessoryViewTests: XCTestCase {
    private func makeAudioItem() -> RssFeedItem {
        RssFeedItem(
            id: "item-1",
            rssFeedId: "feed-1",
            title: "Episode 1",
            url: .init(url: "https://example.com/item-1"),
            publishedAt: Date(timeIntervalSince1970: 0),
            creator: nil,
            categories: [],
            rssFeed: nil,
            mediaContent: nil,
            mediaType: "audio"
        ).applyingEmbed(.playbackFixture(
            id: "item-1", mediaType: "audio", mediaURL: "https://example.com/item-1.mp3", seconds: 600
        ))
    }

    private func makeVideoItem(
        id: String = "item-2",
        mediaURL: String? = nil,
        link: String? = "https://youtube.com/watch?v=abc123",
        videoID: String? = "abc123"
    ) -> RssFeedItem {
        RssFeedItem(
            id: id,
            rssFeedId: "feed-2",
            title: "Video 2",
            url: link.map { .init(url: $0) },
            publishedAt: Date(timeIntervalSince1970: 0),
            creator: nil,
            categories: [],
            rssFeed: nil,
            mediaContent: nil,
            mediaType: "video"
        ).applyingEmbed(.playbackFixture(
            id: id, mediaType: "video", mediaURL: mediaURL, videoID: videoID
        ))
    }

    func testRendersPlayButtonForPlayableAudio() throws {
        let sut = RSSFeedPlaybackAccessoryView(
            item: makeAudioItem(),
            isCurrentItem: false,
            isPlaying: false,
            onPlayPauseTap: {}
        )

        _ = try sut.inspect().find(button: "Play")
    }

    func testRendersNoninteractiveUnavailableLabelForEmbedOnlyVideo() throws {
        let sut = RSSFeedPlaybackAccessoryView(
            item: makeVideoItem(),
            isCurrentItem: false,
            isPlaying: false,
            onPlayPauseTap: {}
        )

        XCTAssertEqual(try sut.inspect().find(text: "Video unavailable").string(), "Video unavailable")
        XCTAssertEqual(try sut.inspect().find(text: "Open source").string(), "Open source")
        XCTAssertEqual(try sut.inspect().findAll(ViewType.Link.self).count, 1)
        XCTAssertTrue(try sut.inspect().findAll(ViewType.Button.self).isEmpty)
    }

    func testDoesNotPlayVideoFromTheItemEnclosure() throws {
        let sut = RSSFeedPlaybackAccessoryView(
            item: makeVideoItem(mediaURL: "https://example.com/video.mp4"),
            isCurrentItem: true,
            isPlaying: true,
            onPlayPauseTap: {}
        )

        XCTAssertNoThrow(try sut.inspect().find(text: "Video unavailable"))
        XCTAssertTrue(try sut.inspect().findAll(ViewType.Button.self).isEmpty)
    }

    func testRendersUnavailableLabelForProviderlessEmbedOnlyVideo() throws {
        let sut = RSSFeedPlaybackAccessoryView(
            item: makeVideoItem(link: nil, videoID: nil),
            isCurrentItem: false,
            isPlaying: false,
            onPlayPauseTap: {}
        )

        XCTAssertEqual(try sut.inspect().find(text: "Video unavailable").string(), "Video unavailable")
        XCTAssertTrue(try sut.inspect().findAll(ViewType.Link.self).isEmpty)
        XCTAssertTrue(try sut.inspect().findAll(ViewType.Button.self).isEmpty)
    }

    func testRendersExternalFallbackLinkForAudioWithoutDirectPlayback() throws {
        let item = RssFeedItem(
            id: "item-audio-link-only",
            rssFeedId: "feed-1",
            title: "Episode",
            url: .init(url: "https://example.com/item-audio-link-only"),
            publishedAt: Date(timeIntervalSince1970: 0),
            creator: nil,
            categories: [],
            mediaContent: nil,
            mediaType: "audio"
        )
        let sut = RSSFeedPlaybackAccessoryView(
            item: item,
            isCurrentItem: false,
            isPlaying: false,
            onPlayPauseTap: {}
        )

        XCTAssertEqual(try sut.inspect().find(text: "Open episode").string(), "Open episode")
    }
}
