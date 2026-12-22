import SwiftUI
import ViewInspector
@testable import VouchaDesignSystem
import VouchaModels
import VouchaTestSupport
import XCTest

extension ProviderEmbedPlayerSheet: PopupPresenter {
    public var onDismiss: (() -> Void)? {
        nil
    }
}

@MainActor
private final class HandoffRecorder {
    var sawPresentedPlayer: Bool?
}

@MainActor
final class ProviderEmbedPreviewTests: XCTestCase {
    func testRendersServerTitleAndAlwaysVisibleSourceActionBeforePlayback() throws {
        let sut = try ProviderEmbedPreview(embed: embed(playerURL: "https://www.youtube-nocookie.com/embed/video-123"))

        XCTAssertNoThrow(try sut.inspect().find(text: "oEmbed title"))
        XCTAssertNoThrow(try sut.inspect().find(text: "Play video"))
        XCTAssertNoThrow(try sut.inspect().find(ViewType.Link.self))

    }

    func testDoesNotOfferPlayerForUnapprovedServerURL() throws {
        let sut = try ProviderEmbedPreview(embed: embed(playerURL: "https://example.com/embed/video-123"))

        XCTAssertThrowsError(try sut.inspect().find(text: "Play video"))
        XCTAssertNoThrow(try sut.inspect().find(ViewType.Link.self))
    }

    func testDoesNotRenderAnInsecureSourceLink() throws {
        let sut = try ProviderEmbedPreview(embed: embed(
            playerURL: "https://www.youtube-nocookie.com/embed/video-123",
            sourceURL: "http://example.com/source"
        ))

        XCTAssertThrowsError(try sut.inspect().find(ViewType.Link.self))
        XCTAssertThrowsError(try sut.inspect().find(text: "Play video"))
    }

    func testDoesNotOfferPlayerWithoutSourceAction() throws {
        let sut = try ProviderEmbedPreview(embed: embed(
            playerURL: "https://www.youtube-nocookie.com/embed/video-123",
            sourceURL: ""
        ))

        XCTAssertThrowsError(try sut.inspect().find(text: "Play video"))
        XCTAssertThrowsError(try sut.inspect().find(ViewType.Link.self))
    }

    func testRendersSafeThumbnailAndDescription() throws {
        let embed = try JSONDecoder.vouchaFixtureDecoder.decode(
            UrlEmbed.self,
            from: Data(#"""
            {
              "source_url": "https://example.com/source",
              "title": "oEmbed title",
              "description": "Safe oEmbed description",
              "thumbnail_url": "https://images.example/thumbnail.jpg"
            }
            """#.utf8)
        )
        let sut = ProviderEmbedPreview(embed: embed)

        let thumbnail = try sut.inspect().find(ViewType.View<AsyncImageView>.self).actualView()

        XCTAssertEqual(thumbnail.resolvedURLString, "https://images.example/thumbnail.jpg")
        XCTAssertNoThrow(try sut.inspect().find(text: "Safe oEmbed description"))
    }

    func testApprovedPlayerActionBuildsApprovedPlayerSourceContent() async throws {
        let preview = try ProviderEmbedPreview(embed: embed(
            playerURL: "https://www.youtube-nocookie.com/embed/video-123"
        ))

        try await ViewHosting.host(preview) {
            let playButton = try preview.inspect().find(button: "Play video")
            try playButton.tap()
            await Task.yield()

            let playerSheet = try playButton.modifier(ProviderEmbedPlayerSheet.self).actualView()
            let presentedSheet = try playerSheet.popupBuilder().inspect().anyView()
            XCTAssertNoThrow(try presentedSheet.find(viewWithAccessibilityIdentifier: "provider-embed-player"))
            let links = presentedSheet.findAll(ViewType.Link.self)
            XCTAssertEqual(links.count, 1)
            XCTAssertEqual(try XCTUnwrap(links.first).url(), URL(string: "https://example.com/source"))
            XCTAssertNoThrow(try presentedSheet.find(text: "Open source"))
        }
    }

    func testOffersMp4PlaybackOnlyAfterTheTapAndPrefersTheProviderPlayer() throws {
        let state = ProviderEmbedPlaybackState()
        let sut = try ProviderEmbedPreview(embed: mp4Embed(), state: state)

        XCTAssertThrowsError(try sut.inspect().find(viewWithAccessibilityIdentifier: "direct-video-player"))
        XCTAssertFalse(state.isPresented)
        try sut.inspect().find(button: "Play video").tap()
        XCTAssertTrue(state.isPresented)

        let sheet = try sut.inspect().find(button: "Play video").modifier(ProviderEmbedPlayerSheet.self).actualView()
        XCTAssertEqual(sheet.playback.kind, .directVideo)
        let presented = try sheet.popupBuilder().inspect()
        XCTAssertNoThrow(try presented.find(viewWithAccessibilityIdentifier: "direct-video-player"))

        let preferred = try ProviderEmbedPreview(embed: mp4Embed(
            playerURL: "https://player.vimeo.com/video/123"
        ))
        let preferredSheet = try preferred.inspect().find(button: "Play video")
            .modifier(ProviderEmbedPlayerSheet.self).actualView()
        XCTAssertEqual(preferredSheet.playback.kind, .providerPlayer)
    }

    func testStartingAVideoRunsTheEmbeddedPlaybackHandoffFirst() async throws {
        let state = ProviderEmbedPlaybackState()
        let handoff = HandoffRecorder()
        // A provider player, not an MP4: hosting AVKit's VideoPlayer crashes the test process.
        let preview = try ProviderEmbedPreview(
            embed: embed(playerURL: "https://www.youtube-nocookie.com/embed/video-123"),
            state: state
        )
        .environment(\.willStartEmbeddedPlayback) { handoff.sawPresentedPlayer = state.isPresented }

        try await ViewHosting.host(preview) {
            XCTAssertNil(handoff.sawPresentedPlayer)
            try preview.inspect().find(button: "Play video").tap()
            await Task.yield()

            XCTAssertEqual(handoff.sawPresentedPlayer, false)
            XCTAssertTrue(state.isPresented)
        }
    }

    func testFailedPlaybackFallsBackToTheOutboundLink() throws {
        let state = ProviderEmbedPlaybackState()
        let sut = try ProviderEmbedPreview(embed: mp4Embed(), state: state)
        try sut.inspect().find(button: "Play video").tap()
        let sheet = try sut.inspect().find(button: "Play video").modifier(ProviderEmbedPlayerSheet.self).actualView()

        sheet.onFailure()

        XCTAssertFalse(state.isPresented)
        XCTAssertThrowsError(try sut.inspect().find(button: "Play video"))
        XCTAssertEqual(
            try sut.inspect().find(ViewType.Link.self).url(),
            URL(string: "https://example.com/source")
        )
    }

    func testDoesNotOfferPlayerFromAnEnclosureWithoutMp4Url() throws {
        let embed = try JSONDecoder.vouchaFixtureDecoder.decode(UrlEmbed.self, from: Data(#"""
        { "source_url": "https://example.com/source", "media_type": "video",
          "enclosure_url": "https://cdn.twit.tv/episode.mp4", "enclosure_type": "video/mp4" }
        """#.utf8))
        let sut = ProviderEmbedPreview(embed: embed)

        XCTAssertThrowsError(try sut.inspect().find(text: "Play video"))
        XCTAssertNoThrow(try sut.inspect().find(ViewType.Link.self))
    }

    private func mp4Embed(playerURL: String = "") throws -> UrlEmbed {
        try JSONDecoder.vouchaFixtureDecoder.decode(UrlEmbed.self, from: Data(#"""
        { "source_url": "https://example.com/source", "player_url": "\#(playerURL)",
          "mp4_url": "https://cdn.twit.tv/episode.mp4" }
        """#.utf8))
    }

    private func embed(playerURL: String, sourceURL: String = "https://example.com/source") throws -> UrlEmbed {
        try JSONDecoder.vouchaFixtureDecoder.decode(UrlEmbed.self, from: Data(#"""
        { "source_url": "\#(sourceURL)", "title": "oEmbed title", "player_url": "\#(playerURL)" }
        """#.utf8))
    }
}
