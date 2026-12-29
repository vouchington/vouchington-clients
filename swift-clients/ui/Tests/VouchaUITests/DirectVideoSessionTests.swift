import AVFoundation
@testable import VouchaDesignSystem
import XCTest

@MainActor
final class DirectVideoSessionTests: XCTestCase {
    func testOnlyFirstPlayingTransitionForCurrentVideoCounts() throws {
        let session = DirectVideoSession(url: URL(fileURLWithPath: "/video.mp4")) {}
        var starts = 0
        session.start { starts += 1 }
        let old = try XCTUnwrap(session.player.currentItem)
        session.start { starts += 1 }
        let current = try XCTUnwrap(session.player.currentItem)
        session.playbackChanged(.playing, item: old)
        session.playbackChanged(.waitingToPlayAtSpecifiedRate, item: current)
        XCTAssertEqual(starts, 0)
        session.playbackChanged(.playing, item: current)
        session.playbackChanged(.paused, item: current)
        session.playbackChanged(.playing, item: current)
        XCTAssertEqual(starts, 1)
        session.stop()
    }

    func testPauseControlFollowsPlayback() {
        let session = DirectVideoSession(url: URL(fileURLWithPath: "/nonexistent/episode.mp4")) {}
        XCTAssertFalse(session.isPlaying)

        session.start()
        XCTAssertTrue(session.isPlaying)
        session.togglePlayback()
        XCTAssertFalse(session.isPlaying)
        session.togglePlayback()
        XCTAssertTrue(session.isPlaying)

        session.stop()
        XCTAssertFalse(session.isPlaying)
    }

    func testPlayAfterTheEndSeeksToTheStartOnce() {
        let seeks = SeekCount()
        let session = DirectVideoSession(
            url: URL(fileURLWithPath: "/nonexistent/episode.mp4"),
            seekToStart: { _ in seeks.value += 1 },
            onFailure: {}
        )
        session.start()
        session.togglePlayback()
        session.togglePlayback()
        XCTAssertEqual(seeks.value, 0)

        postEnd(of: session.player.currentItem)
        XCTAssertFalse(session.isPlaying)
        session.togglePlayback()
        XCTAssertTrue(session.isPlaying)
        XCTAssertEqual(seeks.value, 1)

        session.togglePlayback()
        session.togglePlayback()
        XCTAssertEqual(seeks.value, 1)
        session.stop()
    }

    func testIgnoresTheEndOfAnyItemButItsOwnAndStopsObservingWhenStopped() {
        let seeks = SeekCount()
        let url = URL(fileURLWithPath: "/nonexistent/episode.mp4")
        let session = DirectVideoSession(url: url, seekToStart: { _ in seeks.value += 1 }, onFailure: {})
        session.start()

        postEnd(of: AVPlayerItem(url: url))
        XCTAssertTrue(session.isPlaying)

        let stoppedItem = session.player.currentItem
        session.stop()
        postEnd(of: stoppedItem)
        session.togglePlayback()
        XCTAssertEqual(seeks.value, 0)
    }

    private func postEnd(of item: AVPlayerItem?) {
        NotificationCenter.default.post(name: .AVPlayerItemDidPlayToEndTime, object: item)
    }

    func testLoadsNothingUntilStartedAndReportsAnUnplayableFile() async {
        let failed = expectation(description: "playback failure")
        failed.assertForOverFulfill = false
        let missing = URL(fileURLWithPath: "/nonexistent/episode.mp4")
        let session = DirectVideoSession(url: missing) { failed.fulfill() }

        XCTAssertNil(session.player.currentItem)
        session.start()

        await fulfillment(of: [failed], timeout: 10)
        session.stop()
        XCTAssertNil(session.player.currentItem)
    }
}

@MainActor
private final class SeekCount {
    var value = 0
}
