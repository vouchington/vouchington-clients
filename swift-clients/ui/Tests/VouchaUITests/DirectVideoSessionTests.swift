@testable import VouchaDesignSystem
import XCTest

@MainActor
final class DirectVideoSessionTests: XCTestCase {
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
