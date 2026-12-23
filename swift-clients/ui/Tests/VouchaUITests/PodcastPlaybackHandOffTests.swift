@testable import VouchaFeatures
import XCTest

extension PodcastPlaybackControllerTests {
    func testEmbeddedPlaybackCancelsAStartThatIsStillLoading() async throws {
        let sessionManager = try await makeSignedInSessionManager()
        let path = "/api/v1/podcast-episodes/item-1/playback-position"
        CannedFeedURLProtocol.handlers[path] = (
            Data(#"{"playback_position":{"position_seconds":42.5,"completed_at":null}}"#.utf8),
            200
        )
        CannedFeedURLProtocol.suspendResponse(path: path)
        let lookup = CannedFeedURLProtocol.requestBarrier(path: path, method: "GET")
        let controller = PodcastPlaybackController(client: makeClient(), sessionManager: sessionManager)
        let item = makeAudioItem()
        let start = Task { @MainActor in await controller.togglePlayback(for: item) }
        addTeardownBlock { @MainActor in
            CannedFeedURLProtocol.releaseResponse(path: path)
            await start.value
        }
        _ = try await lookup.wait()

        controller.pauseForEmbeddedPlayback()
        XCTAssertFalse(controller.isLoading)
        CannedFeedURLProtocol.releaseResponse(path: path)
        await start.value

        XCTAssertFalse(controller.isPlaying)
        XCTAssertEqual(controller.player.rate, 0)

        await controller.togglePlayback(for: item)

        XCTAssertTrue(controller.isPlaying)
        XCTAssertEqual(controller.currentTimeSeconds, 42.5, accuracy: 0.01)
        await controller.drainPersistenceOperations()
        XCTAssertTrue(playbackWrites(path: path).isEmpty)
    }

    func testAPositionChosenAfterACancelledStartWinsOverTheSavedOne() async throws {
        let sessionManager = try await makeSignedInSessionManager()
        let path = "/api/v1/podcast-episodes/item-1/playback-position"
        CannedFeedURLProtocol.handlers[path] = (
            Data(#"{"playback_position":{"position_seconds":42.5,"completed_at":null}}"#.utf8),
            200
        )
        CannedFeedURLProtocol.suspendResponse(path: path)
        let lookup = CannedFeedURLProtocol.requestBarrier(path: path, method: "GET")
        let controller = PodcastPlaybackController(client: makeClient(), sessionManager: sessionManager)
        let item = makeAudioItem()
        let start = Task { @MainActor in await controller.togglePlayback(for: item) }
        addTeardownBlock { @MainActor in
            CannedFeedURLProtocol.releaseResponse(path: path)
            await start.value
        }
        _ = try await lookup.wait()

        controller.pauseForEmbeddedPlayback()
        CannedFeedURLProtocol.releaseResponse(path: path)
        await start.value
        controller.seek(to: 120)
        await controller.togglePlayback(for: item)

        XCTAssertTrue(controller.isPlaying)
        XCTAssertEqual(controller.currentTimeSeconds, 120, accuracy: 0.01)
    }

    func testEmbeddedPlaybackCancelsAStartStillSavingThePreviousEpisode() async throws {
        let sessionManager = try await makeSignedInSessionManager()
        let chaptersPath = "/api/v1/podcast-episodes/item-1/chapters"
        CannedFeedURLProtocol.handlers[chaptersPath] = (
            Data(#"{"chapters":[{"start_seconds":0,"end_seconds":30,"title":"Intro","is_visible":true}]}"#.utf8),
            200
        )
        let controller = PodcastPlaybackController(client: makeClient(), sessionManager: sessionManager)
        let previous = makeAudioItem(id: "item-1")
        await controller.start(previous)
        let path = "/api/v1/podcast-episodes/item-1/playback-position"
        CannedFeedURLProtocol.suspendResponse(path: path)
        let write = CannedFeedURLProtocol.requestBarrier(path: path, method: "PUT")
        let next = makeAudioItem(id: "item-2")
        let start = Task { @MainActor in await controller.togglePlayback(for: next) }
        addTeardownBlock { @MainActor in
            CannedFeedURLProtocol.releaseResponse(path: path)
            await start.value
        }
        _ = try await write.wait()

        controller.pauseForEmbeddedPlayback()
        CannedFeedURLProtocol.releaseResponse(path: path)
        await start.value

        XCTAssertEqual(controller.currentItem?.id, "item-1")
        XCTAssertFalse(controller.isPlaying)
        XCTAssertEqual(controller.player.rate, 0)

        await controller.togglePlayback(for: previous)
        await controller.chapterLoadTask?.value

        XCTAssertTrue(controller.isPlaying)
        XCTAssertEqual(controller.chapters.map(\.title), ["Intro"])
    }
}
