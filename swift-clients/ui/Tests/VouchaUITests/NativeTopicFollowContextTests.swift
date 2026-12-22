import Foundation
import ViewInspector
@testable import VouchaAPI
import VouchaCore
@testable import VouchaFeatures
import VouchaLocalization
import XCTest

@MainActor
final class NativeTopicFollowContextTests: NativeRouteSurfaceViewModelTestCase {
    private let path = "/api/v1/topics/topic-1/follow-context"

    func testLowerBoundPageContinuesWithItsCursorAndRetriesAFailure() async throws {
        respond("native.topics.follow-context.lower-bound-page")
        let viewModel = try NativeTopicFollowContextViewModel(client: makeClient())
        await viewModel.load(topicId: "topic-1", viewerId: "viewer-1")
        XCTAssertTrue(viewModel.state.canKeepLooking)

        CannedFeedURLProtocol.handlers[path] = (Data("{}".utf8), 500)
        await viewModel.keepLooking()
        XCTAssertTrue(viewModel.state.hasFailed)
        XCTAssertEqual(viewModel.state.users.map(\.username), ["ada"])

        respond("native.topics.follow-context.continuation-page")
        await viewModel.keepLooking()
        XCTAssertFalse(viewModel.state.hasFailed)
        XCTAssertEqual(viewModel.state.users.map(\.username), ["ada", "grace", "linus"])
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.last?.query, "after=fixture-topic-follower-cursor")
    }

    func testSignedOutViewerSendsNothing() async throws {
        let viewModel = try NativeTopicFollowContextViewModel(client: makeClient())
        await viewModel.load(topicId: "topic-1", viewerId: nil)

        XCTAssertFalse(viewModel.state.isVisible)
        XCTAssertFalse(CannedFeedURLProtocol.hasCapturedRequest(path: path))
    }

    func testResponseForThePreviousViewerIsDropped() async throws {
        respond("native.topics.follow-context.exact-page")
        CannedFeedURLProtocol.suspendResponse(path: path)
        let viewModel = try NativeTopicFollowContextViewModel(client: makeClient())
        let stale = Task { await viewModel.load(topicId: "topic-1", viewerId: "viewer-1") }
        let suspended = await CannedFeedURLProtocol.waitForSuspendedResponse(path: path)
        XCTAssertTrue(suspended)

        await viewModel.load(topicId: "topic-1", viewerId: nil)
        CannedFeedURLProtocol.releaseResponse(path: path)
        await stale.value

        XCTAssertFalse(viewModel.state.hasPage)
        XCTAssertTrue(viewModel.state.users.isEmpty)
    }

    func testSectionRendersLowerBoundCountAndKeepLooking() async throws {
        respond("native.topics.follow-context.lower-bound-page")
        let section = try await section()

        XCTAssertNoThrow(try section.inspect().find(text: "From People You Follow"))
        XCTAssertNoThrow(try section.inspect().find(text: "1+"))
        XCTAssertNoThrow(try section.inspect().find(text: "ada"))
        XCTAssertNoThrow(try section.inspect().find(button: "Keep looking"))
    }

    func testSectionRendersExactCountWithoutContinuation() async throws {
        respond("native.topics.follow-context.exact-page")
        let section = try await section()

        XCTAssertNoThrow(try section.inspect().find(text: "2"))
        XCTAssertThrowsError(try section.inspect().find(button: "Keep looking"))
    }

    func testSectionRendersLoadFailureWithRetry() async throws {
        CannedFeedURLProtocol.handlers[path] = (Data("{}".utf8), 500)
        let section = try await section()

        XCTAssertNoThrow(try section.inspect().find(text: "Could not load more people."))
        XCTAssertNoThrow(try section.inspect().find(button: "Try Again"))
    }

    private func respond(_ fixture: String) {
        CannedFeedURLProtocol.handlers[path] = (ApiFixtureLoader.data(fixture), 200)
    }

    private func section() async throws -> NativeTopicFollowContextSection {
        let client = try makeClient()
        let viewModel = NativeTopicFollowContextViewModel(client: client)
        await viewModel.load(topicId: "topic-1", viewerId: "viewer-1")
        return NativeTopicFollowContextSection(
            topicId: "topic-1",
            viewerId: "viewer-1",
            imageConfig: AppConfig(baseURL: client.baseURL, imageBaseURL: client.imageBaseURL),
            viewModel: viewModel
        )
    }
}
