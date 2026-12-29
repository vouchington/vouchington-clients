import AVFoundation
import VouchaAPI
import VouchaAuth
@testable import VouchaFeatures
import XCTest

@MainActor
extension PodcastPlaybackControllerTests {
    func testOnlyFirstActualPlaybackOfActiveSourceIsSent() async throws {
        let client = makeClient()
        let session = try await makeSignedInSessionManager()
        let controller = PodcastPlaybackController(client: client, sessionManager: session)
        let path = "/api/v1/events"
        CannedFeedURLProtocol.handlers[path] = (Data(), 204)
        let id = "01946c42-8f00-7000-8000-000000000001"
        let old = AVPlayerItem(url: URL(fileURLWithPath: "/unused-episode.mp3"))
        controller.player.replaceCurrentItem(with: old)
        controller.observeFirstPlay(old, episode: id)
        let stale = try XCTUnwrap(controller.firstPlayQueue)
        let source = AVPlayerItem(url: URL(fileURLWithPath: "/current-episode.mp3"))
        controller.player.replaceCurrentItem(with: source)
        controller.observeFirstPlay(source, episode: id)
        let queue = try XCTUnwrap(controller.firstPlayQueue)
        controller.playbackChanged(.playing, source: old, episode: id, queue: stale)
        controller.playbackChanged(.waitingToPlayAtSpecifiedRate, source: source, episode: id, queue: queue)
        XCTAssertNil(stale.productSignalTask)
        XCTAssertNil(queue.productSignalTask)
        for status in [AVPlayer.TimeControlStatus.playing, .paused, .playing] {
            controller.playbackChanged(status, source: source, episode: id, queue: queue)
        }
        await queue.productSignalTask?.value
        let requests = CannedFeedURLProtocol.capturedRequests.filter { $0.url.path == path }
        XCTAssertEqual(requests.count, 1)
        let body = try XCTUnwrap(CannedFeedURLProtocol.capturedBodies.last ?? nil)
        XCTAssertEqual(try JSONDecoder().decode([String: [[String: String]]].self, from: Data(body.utf8)), [
            "events": [["type": "play", "target_kind": "rss_feed_item", "target_id": id]]
        ])
        XCTAssertNil(controller.firstPlayObservation)
        XCTAssertNil(ProductEvent(playing: .rssFeedItem, id: "no-id"))
    }

    func testEachNewEpisodeCountsUntilTheSessionEnds() async throws {
        let client = makeClient()
        let session = try await makeSignedInSessionManager()
        let controller = PodcastPlaybackController(client: client, sessionManager: session)
        let path = "/api/v1/events"
        CannedFeedURLProtocol.handlers[path] = (Data(), 204)
        for number in 1 ... 3 {
            let id = "01946c42-8f00-7000-8000-00000000000\(number)"
            let item = AVPlayerItem(url: URL(fileURLWithPath: "/episode-\(number).mp3"))
            controller.player.replaceCurrentItem(with: item)
            controller.observeFirstPlay(item, episode: id)
            let queue = try XCTUnwrap(controller.firstPlayQueue)
            if number == 3 {
                await session.signOut()
                XCTAssertFalse(session.isSignedIn)
            }
            controller.playbackChanged(.playing, source: item, episode: id, queue: queue)
            await queue.productSignalTask?.value
            XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), min(number, 2))
        }
    }
}
