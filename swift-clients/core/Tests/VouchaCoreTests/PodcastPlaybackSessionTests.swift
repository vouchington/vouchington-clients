import VouchaModels
import XCTest

final class PodcastPlaybackSessionTests: XCTestCase {
    func testSuccessiveReportsShareASessionAndStrictlyIncrease() {
        var session = PodcastPlaybackSession()

        let first = session.nextReport()
        let second = session.nextReport()
        let third = session.nextReport()

        XCTAssertEqual(first.playbackSessionId, second.playbackSessionId)
        XCTAssertEqual(second.playbackSessionId, third.playbackSessionId)
        XCTAssertGreaterThanOrEqual(first.sequence, 0)
        XCTAssertGreaterThan(second.sequence, first.sequence)
        XCTAssertGreaterThan(third.sequence, second.sequence)
    }

    func testEachPlayerHasItsOwnSession() {
        var first = PodcastPlaybackSession()
        var second = PodcastPlaybackSession()

        XCTAssertNotEqual(first.nextReport().playbackSessionId, second.nextReport().playbackSessionId)
    }
}
