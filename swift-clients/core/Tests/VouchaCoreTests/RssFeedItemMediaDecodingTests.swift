import Foundation
@testable import VouchaModels
import XCTest

final class RssFeedItemMediaDecodingTests: XCTestCase {
    private let decoder: JSONDecoder = {
        let decoder = JSONDecoder()
        decoder.keyDecodingStrategy = .convertFromSnakeCase
        decoder.dateDecodingStrategy = .iso8601
        return decoder
    }()

    func testAudioUsesEmbedAndThumbnailMapsWithoutSerializingPlaybackData() throws {
        let feed = try decoder.decode(
            RssFeedItemFeedResponse.self, from: ApiFixtureLoader.data("swift.integration.rss-feed-items.audio")
        )
        let item = try XCTUnwrap(feed.rssFeedItems["episode-1"])
        XCTAssertEqual(item.title, "Test Podcast Episode 1")
        XCTAssertEqual(item.sourceTitle, "Example Podcast Feed")
        XCTAssertEqual(item.externalURLString, "https://example.com/podcast-ep-1")
        XCTAssertEqual(item.playbackKind, .externalAudio(url: item.externalURLString))
        XCTAssertNil(item.durationSeconds)
        let playable = item.applyingEmbed(feed.rssFeedItemEmbeds?[item.id])
            .replacingThumbnailURL(feed.rssFeedItemThumbnailUrl?[item.id])
        XCTAssertEqual(
            playable.displayThumbnailURLString,
            "https://images.example.com/sideload/episode-1-thumbnail.jpg?w=400"
        )
        XCTAssertEqual(playable.durationSeconds, 1_830)
        XCTAssertEqual(playable.playbackKind, .audio(url: "https://example.com/podcast-ep-1.mp3"))
        XCTAssertTrue(playable.hasPlayableMedia)
        XCTAssertFalse(playable.applyingEmbed(nil).hasPlayableMedia)
        let encoded = try JSONEncoder().encode(playable)
        let restored = try JSONDecoder().decode(RssFeedItem.self, from: encoded)
        XCTAssertEqual(restored.playbackKind, item.playbackKind)
        XCTAssertNil(restored.durationSeconds)
    }

    func testPlaybackTruncatesFractionalSecondsAndRejectsInvalidDurations() throws {
        let item = try decoder.decode(RssFeedItem.self, from: Data(#"{"id":"episode","rss_feed_id":"feed"}"#.utf8))
        func duration(_ seconds: String) throws -> Int? {
            let data = Data(#"{"duration_seconds":\#(seconds)}"#.utf8)
            return try item.applyingEmbed(decoder.decode(UrlEmbed.self, from: data)).durationSeconds
        }
        XCTAssertEqual(try duration("42.125"), 42)
        XCTAssertEqual(try duration("42.999"), 42)
        XCTAssertNil(try duration("-1"))
        XCTAssertNil(try duration("9223372036854775808"))
    }

    func testVideoUsesEmbedProviderWithoutEnablingDirectPlayback() throws {
        let feed = try decoder.decode(
            RssFeedItemFeedResponse.self, from: ApiFixtureLoader.data("swift.integration.rss-feed-items.video")
        )
        let raw = try XCTUnwrap(feed.rssFeedItems["item-1"])
        let item = raw.applyingEmbed(feed.rssFeedItemEmbeds?[raw.id])
        XCTAssertEqual(item.playbackKind, .embedOnlyVideo(platform: "youtube", videoID: "video-123"))
        XCTAssertFalse(item.hasPlayableMedia)
    }

    func testRemovedInlineMediaCannotOverrideServerSidecars() throws {
        let item = try decoder.decode(RssFeedItem.self, from: Data(#"""
        {
          "id": "item-1", "rss_feed_id": "feed-1", "media_type": "audio",
          "lingua_rs_detected_language": "en", "enclosure_url": "https://example.com/untrusted.mp3",
          "data": { "link": "https://example.com/stale", "duration_seconds": 42, "thumbnail_url": "stale" }
        }
        """#.utf8))
        XCTAssertNil(item.externalURLString)
        XCTAssertNil(item.durationSeconds)
        XCTAssertNil(item.displayThumbnailURLString)
        XCTAssertEqual(item.playbackKind, .externalAudio(url: nil))
        let updated = item.replacingThumbnailURL("https://example.com/proxy.jpg")
        XCTAssertEqual(updated.linguaRsDetectedLanguage, "en")
        XCTAssertEqual(updated.displayThumbnailURLString, "https://example.com/proxy.jpg")
    }

    func testClassifiesVimeoAndProviderlessVideoMetadataAsEmbedOnly() throws {
        let vimeo = try decoder.decode(RssFeedItem.self, from: Data(#"""
        {
          "id": "item-vimeo", "rss_feed_id": "feed-1", "title": "Vimeo",
          "published_at": "2026-01-01T00:00:00Z", "media_type": "video",
          "video_platform": "vimeo"
        }
        """#.utf8))
        let providerless = try decoder.decode(RssFeedItem.self, from: Data(#"""
        {
          "id": "item-providerless", "rss_feed_id": "feed-1", "title": "Video",
          "published_at": "2026-01-01T00:00:00Z", "media_type": "video"
        }
        """#.utf8))
        let unknownProvider = try decoder.decode(RssFeedItem.self, from: Data(#"""
        {
          "id": "item-unknown", "rss_feed_id": "feed-1", "title": "Video",
          "published_at": "2026-01-01T00:00:00Z", "video_platform": "unknown"
        }
        """#.utf8))

        XCTAssertEqual(vimeo.playbackKind, .embedOnlyVideo(platform: "vimeo", videoID: nil))
        XCTAssertEqual(providerless.playbackKind, .embedOnlyVideo(platform: nil, videoID: nil))
        XCTAssertEqual(unknownProvider.playbackKind, .embedOnlyVideo(platform: "unknown", videoID: nil))
        XCTAssertFalse(vimeo.hasPlayableMedia)
        XCTAssertFalse(providerless.hasPlayableMedia)
        XCTAssertFalse(unknownProvider.hasPlayableMedia)
    }

    func testEffectiveAudioMIMETypeTakesPrecedenceOverProviderVideoMetadataWithoutDirectURL() throws {
        let item = try decoder.decode(RssFeedItem.self, from: Data(#"""
        {
          "id": "item-audio-mime", "rss_feed_id": "feed-1", "title": "Audio",
          "url": { "url": "https://example.com/audio" }, "published_at": "2026-01-01T00:00:00Z",
          "video_platform": "youtube",
          "media_content": { "url": null, "type": " AUDIO/MPEG ", "medium": null, "duration": null }
        }
        """#.utf8))

        XCTAssertEqual(item.playbackKind, .externalAudio(url: "https://example.com/audio"))
        XCTAssertFalse(item.hasPlayableMedia)
    }

    func testMediaContentMediumTakesPrecedenceOverConflictingAudioMIMEType() throws {
        let item = try decoder.decode(RssFeedItem.self, from: Data(#"""
        {
          "id": "item-video-medium", "rss_feed_id": "feed-1", "title": "Video",
          "url": { "url": "https://example.com/video" }, "published_at": "2026-01-01T00:00:00Z",
          "video_platform": "youtube",
          "media_content": { "url": null, "type": "audio/mpeg", "medium": "video", "duration": null }
        }
        """#.utf8))

        XCTAssertEqual(item.mediaType, "video")
        XCTAssertEqual(item.playbackKind, .embedOnlyVideo(platform: "youtube", videoID: nil))
        XCTAssertFalse(item.hasPlayableMedia)
    }

    func testEffectiveVideoMIMETypeWithoutDirectURLIsEmbedOnly() throws {
        let item = try decoder.decode(RssFeedItem.self, from: Data(#"""
        {
          "id": "item-video-mime", "rss_feed_id": "feed-1", "title": "Video",
          "url": { "url": "https://example.com/video" }, "published_at": "2026-01-01T00:00:00Z",
          "media_content": { "url": null, "type": " VIDEO/MP4 ", "medium": null, "duration": null }
        }
        """#.utf8))

        XCTAssertEqual(item.mediaType, " VIDEO/MP4 ")
        XCTAssertEqual(item.playbackKind, .embedOnlyVideo(platform: nil, videoID: nil))
        XCTAssertFalse(item.hasPlayableMedia)
    }

    func testPlaybackKindCoversUnavailableAudioDirectVideoAndFallbackThumbnail() {
        let audioWithoutURL = RssFeedItem(
            id: "audio-missing",
            rssFeedId: "feed-1",
            title: "Audio",
            url: .init(url: "https://example.com/audio"),
            publishedAt: Date(timeIntervalSince1970: 0),
            creator: nil,
            categories: [],
            rssFeed: .init(
                id: "feed-1",
                title: "Podcast",
                feedType: "podcast",
                rssFeedUrl: .init(url: "https://example.com/rss"),
                hostname: nil,
                topic: nil,
                publisherType: nil,
                podcastShow: .init(coverArtUrl: "https://example.com/show.jpg")
            ),
            mediaContent: nil,
            mediaType: "audio"
        )
        let enclosureVideo = RssFeedItem(
            id: "video-direct",
            rssFeedId: "feed-1",
            title: "Video",
            url: .init(url: "https://example.com/video"),
            publishedAt: Date(timeIntervalSince1970: 0),
            creator: nil,
            categories: [],
            mediaContent: .init(
                url: "https://example.com/video.mp4",
                type: "video/mp4",
                medium: "video",
                duration: 120
            ),
            mediaType: "video",
            videoPlatform: "youtube"
        )

        XCTAssertEqual(audioWithoutURL.playbackKind, .externalAudio(url: "https://example.com/audio"))
        XCTAssertFalse(audioWithoutURL.hasPlayableMedia)
        XCTAssertEqual(audioWithoutURL.displayThumbnailURLString, "https://example.com/show.jpg")
        XCTAssertEqual(enclosureVideo.playbackKind, .embedOnlyVideo(platform: "youtube", videoID: nil))
        XCTAssertFalse(enclosureVideo.hasPlayableMedia)
    }

    func testMissingFlatAndEmbeddedFeedIdThrows() {
        let json = Data(
            #"""
            {
              "id": "item-missing-feed",
              "title": "Broken item",
              "published_at": "2026-01-01T00:00:00Z",
              "categories": []
            }
            """#
            .utf8
        )

        XCTAssertThrowsError(try decoder.decode(RssFeedItem.self, from: json)) { error in
            guard case DecodingError.keyNotFound = error else {
                return XCTFail("Expected keyNotFound, got \(error)")
            }
        }
    }

    func testEmptyVideoIdentifiersWithoutVideoMetadataRemainUnavailable() throws {
        let json = Data(
            #"""
            {
              "id": "item-empty-video",
              "rss_feed_id": "feed-1",
              "title": "Video",
              "link": null,
              "published_at": "2026-01-01T00:00:00Z",
              "media_type": null,
              "video_id": "   ",
              "video_platform": ""
            }
            """#
            .utf8
        )

        let item = try decoder.decode(RssFeedItem.self, from: json)
        XCTAssertEqual(item.playbackKind, .unavailable)
    }

    func testPartialPodcastSidecarPreservesCoverArtFallback() throws {
        let json = Data(
            #"""
            {
              "id": "item-cover-only",
              "rss_feed": {
                "id": "feed-1",
                "title": null,
                "feed_type": null,
                "rss_feed_url": null,
                "podcast_show": {
                  "cover_art_url": "https://images.example.com/sideload/show-cover.jpg"
                }
              },
              "title": "Episode",
              "published_at": "2026-01-01T00:00:00Z",
              "media_type": "audio"
            }
            """#
            .utf8
        )

        let item = try decoder.decode(RssFeedItem.self, from: json)
        XCTAssertEqual(item.displayThumbnailURLString, "https://images.example.com/sideload/show-cover.jpg")
    }
}
