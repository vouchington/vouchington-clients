import Foundation
@testable import VouchaModels
import XCTest

final class UrlEmbedPlaybackTests: XCTestCase {
    private let source = URL(string: "https://example.com/article")
    private let mp4 = "https://cdn.twit.tv/promo/episode.mp4"

    func testAuthorizedProviderPlayerWinsOverMp4() throws {
        let players = [
            "https://www.youtube-nocookie.com/embed/video-1",
            "https://player.vimeo.com/video/123",
            "https://video.blender.org/videos/embed/9c9de5e8-0a1e-484a-b099-e80766180a6d?p2p=0",
            "https://video.blender.org/videos/embed/2sPJnqdwDZ5ksKsUs2Sdau?p2p=0"
        ]

        for player in players {
            let playback = try XCTUnwrap(embed(playerURL: player, mp4URL: mp4).approvedPlayback)

            XCTAssertEqual(playback.kind, .providerPlayer, player)
            XCTAssertEqual(playback.mediaURL.absoluteString, player)
            XCTAssertEqual(playback.sourceURL, source)
        }
    }

    func testMp4PlaysWhenThereIsNoAuthorizedProviderPlayer() throws {
        for player in [nil, "https://example.com/embed/video-1"] {
            for url in [mp4, "https://twit.cachefly.net/promo/episode.mp4"] {
                let playback = try XCTUnwrap(embed(playerURL: player, mp4URL: url).approvedPlayback)

                XCTAssertEqual(playback.kind, .directVideo)
                XCTAssertEqual(playback.mediaURL.absoluteString, url)
                XCTAssertEqual(playback.sourceURL, source)
            }
        }
    }

    func testNoOtherFieldBecomesAPlayerWithoutMp4Url() throws {
        let value = try JSONDecoder.vouchaFixtureDecoder.decode(UrlEmbed.self, from: Data(#"""
        { "source_url": "https://cdn.twit.tv/promo/link.mp4", "media_type": "video",
          "enclosure_url": "https://cdn.twit.tv/promo/episode.mp4", "enclosure_type": "video/mp4" }
        """#.utf8))

        XCTAssertNil(value.approvedPlayback)
    }

    func testRejectsMp4UrlsOutsideTheReviewedForm() throws {
        let rejected = [
            "http://cdn.twit.tv/episode.mp4",
            "https://cdn.twit.tv.example.com/episode.mp4",
            "https://user@cdn.twit.tv/episode.mp4",
            "https://cdn.twit.tv:8443/episode.mp4",
            "https://cdn.twit.tv/episode.mov",
            "https://cdn.twit.tv/promo/../episode.mp4",
            "https://example.com/episode.mp4"
        ]

        for url in rejected {
            XCTAssertNil(try embed(mp4URL: url).approvedPlayback, url)
        }
    }

    func testRejectsPeerTubePlayersOutsideTheApprovedForm() throws {
        let id = "9c9de5e8-0a1e-484a-b099-e80766180a6d"
        let rejected = [
            "https://video.blender.org/videos/embed/\(id)",
            "https://video.blender.org/videos/embed/\(id)?p2p=1",
            "https://video.blender.org/videos/embed/\(id)?p2p=0&autoplay=1",
            "https://video.blender.org/videos/embed/short?p2p=0",
            "https://video.blender.org/w/\(id)?p2p=0",
            "https://peertube.example/videos/embed/\(id)?p2p=0"
        ]

        for url in rejected {
            XCTAssertNil(try embed(playerURL: url).approvedPlayback, url)
        }
    }

    func testPlaybackNeedsASafeSourceToFallBackTo() throws {
        XCTAssertNil(try embed(mp4URL: mp4, sourceURL: "http://example.com/article").approvedPlayback)
    }

    private func embed(
        playerURL: String? = nil,
        mp4URL: String? = nil,
        sourceURL: String = "https://example.com/article"
    ) throws -> UrlEmbed {
        var fields = ["source_url": sourceURL]
        fields["player_url"] = playerURL
        fields["mp4_url"] = mp4URL
        return try JSONDecoder.vouchaFixtureDecoder.decode(UrlEmbed.self, from: JSONEncoder().encode(fields))
    }
}
