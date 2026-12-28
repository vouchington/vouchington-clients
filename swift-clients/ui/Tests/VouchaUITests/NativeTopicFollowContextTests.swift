import Foundation
import ViewInspector
@testable import VouchaAPI
import VouchaCore
import VouchaDesignSystem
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
        XCTAssertNoThrow(try section.inspect().find(text: "Follow this topic"))
        XCTAssertNoThrow(try section.inspect().find(text: "1+"))
        XCTAssertNoThrow(try section.inspect().find(
            text: "No followed users left a positive signal for this topic yet."
        ))
        XCTAssertNoThrow(try section.inspect().find(text: "ada"))
        XCTAssertNoThrow(try section.inspect().find(button: "Keep looking"))
    }

    func testLaterFollowerPageWithholdsAvatarFromBothFollowerAndVoteRows() async throws {
        let data = ApiFixtureLoader.data("swift.users.followers.default")
        let fixture = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
        var people = try XCTUnwrap(fixture["results"] as? [[String: Any]])
        let empty: [String: Any] = ["users": [], "total": 0]
        let first: [String: Any] = [
            "positive_by_following": ["users": people, "total": 1],
            "negative_by_following": empty,
            "following_topic_followers": [
                "users": people, "total": 1, "total_is_exact": false, "next_cursor": "next"
            ]
        ]
        people[0]["profile_image_placement"] = NSNull()
        let next: [String: Any] = [
            "positive_by_following": empty, "negative_by_following": empty,
            "following_topic_followers": [
                "users": people, "total": 1, "total_is_exact": false, "next_cursor": NSNull()
            ]
        ]
        CannedFeedURLProtocol.queuedHandlers[path] = try [
            (JSONSerialization.data(withJSONObject: first), 200, 0),
            (JSONSerialization.data(withJSONObject: next), 200, 0)
        ]
        let rendered = try await section()
        let before = try rendered.inspect().findAll(Avatar.self)
        XCTAssertEqual(before.count, 2)
        for avatar in before {
            XCTAssertNotNil(try avatar.actualView().imageURL)
        }
        await rendered.viewModel.keepLooking()
        let after = try rendered.inspect().findAll(Avatar.self)
        XCTAssertEqual(after.count, 2)
        for avatar in after {
            XCTAssertNil(try avatar.actualView().imageURL)
            XCTAssertEqual(try avatar.actualView().username, "Friendly User")
        }
    }

    func testSectionRendersExactCountWithoutContinuation() async throws {
        respond("native.topics.follow-context.exact-page")
        let section = try await section()

        XCTAssertNoThrow(try section.inspect().find(text: "2"))
        XCTAssertNoThrow(try section.inspect().find(text: "Positive signals for this topic"))
        XCTAssertNoThrow(try section.inspect().find(text: "Negative signals for this topic"))
        XCTAssertNoThrow(try section.inspect().find(
            text: "No followed users left a negative signal for this topic yet."
        ))
        XCTAssertThrowsError(try section.inspect().find(button: "Keep looking"))
    }

    func testSectionShowsVotesWithoutFollowersAndHowManyMoreAndOpensAVoter() async throws {
        CannedFeedURLProtocol.handlers[path] = (Data("""
        {"positive_by_following":{"total":4,"users":[{"id":"user-9","username":"river"}]},
        "negative_by_following":{"total":0,"users":[]},
        "following_topic_followers":{"total":0,"total_is_exact":true,"users":[],"next_cursor":null}}
        """.utf8), 200)
        var opened: [String] = []
        var rendered = try await section()
        rendered.onNavigate = { opened.append($0) }

        XCTAssertNoThrow(try rendered.inspect().find(text: "and 3 more"))
        XCTAssertNoThrow(try rendered.inspect().find(text: "No followed users follow this topic yet."))
        try rendered.inspect().find(ViewType.Button.self) { button in
            (try? button.find(text: "river")) != nil
        }.tap()
        XCTAssertEqual(opened, ["/user/river"])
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
