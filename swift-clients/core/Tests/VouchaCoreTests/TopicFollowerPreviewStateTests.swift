import Foundation
@testable import VouchaAPI
@testable import VouchaModels
import XCTest

final class TopicFollowerPreviewStateTests: XCTestCase {
    private let key = TopicFollowerPreviewState.Key(topicId: "topic-1", viewerId: "viewer-1")

    func testExactZeroStaysHidden() throws {
        let state = try loaded(page(total: 0, isExact: true, users: [], cursor: nil))

        XCTAssertTrue(state.hasPage)
        XCTAssertFalse(state.isVisible)
        XCTAssertFalse(state.canKeepLooking)
    }

    func testExactCountKeepsServerOrderAndOffersNoContinuation() throws {
        var state = try loaded(fixture("native.topics.follow-context.exact-page"))

        XCTAssertTrue(state.isVisible)
        XCTAssertTrue(state.totalIsExact)
        XCTAssertEqual(state.shownCount, 2)
        XCTAssertEqual(state.users.map(\.username), ["ada", "grace"])
        XCTAssertFalse(state.canKeepLooking)
        XCTAssertNil(state.beginRequest())
    }

    func testLowerBoundThenContinuationMergesWithoutSummingOrDuplicating() throws {
        var state = try loaded(fixture("native.topics.follow-context.lower-bound-page"))
        XCTAssertFalse(state.totalIsExact)
        XCTAssertEqual(state.shownCount, 1)

        let next = try XCTUnwrap(state.beginRequest())
        XCTAssertEqual(next.after, "fixture-topic-follower-cursor")
        XCTAssertNil(state.beginRequest(), "one request at a time")
        try state.finish(next, with: fixture("native.topics.follow-context.continuation-page"))

        XCTAssertEqual(state.users.map(\.username), ["ada", "grace", "linus"])
        XCTAssertEqual(state.shownCount, 3)
        XCTAssertFalse(state.totalIsExact, "a continuation describes only a suffix")
        XCTAssertNil(state.nextCursor)
        XCTAssertFalse(state.canKeepLooking)

        var overlapping = try loaded(fixture("native.topics.follow-context.lower-bound-page"))
        let again = try XCTUnwrap(overlapping.beginRequest())
        try overlapping.finish(again, with: fixture("native.topics.follow-context.lower-bound-page"))
        XCTAssertEqual(overlapping.users.map(\.username), ["ada"])
        XCTAssertEqual(overlapping.total, 1)
    }

    func testVotesWithoutFollowersShowTheSectionWithBothGroups() throws {
        let state = try loaded(page(total: 0, isExact: true, users: [], cursor: nil, positive: (1, ["river"])))

        XCTAssertTrue(state.isVisible)
        XCTAssertEqual(state.positive?.users.map(\.username), ["river"])
        XCTAssertEqual(state.positive?.overflow, 0)
        XCTAssertEqual(state.negative?.total, 0)
        XCTAssertEqual(state.negative?.users.count, 0)

        let negativeOnly = try loaded(page(total: 0, isExact: true, users: [], cursor: nil, negative: (1, ["sam"])))
        XCTAssertTrue(negativeOnly.isVisible)
    }

    func testOnlyAnExactTotalSaysHowManyMore() throws {
        let exact = try loaded(page(
            total: 7, isExact: true, users: ["a"], cursor: nil,
            positive: (3, ["b"]), negative: (2, ["c", "d"])
        ))
        XCTAssertEqual(exact.followerOverflow, 6)
        XCTAssertEqual(exact.positive?.overflow, 2)
        XCTAssertEqual(exact.negative?.overflow, 0)

        let lowerBound = try loaded(page(total: 7, isExact: false, users: ["a"], cursor: "one"))
        XCTAssertEqual(lowerBound.followerOverflow, 0)
        XCTAssertTrue(lowerBound.canKeepLooking)
    }

    func testVoteGroupsFromTheFirstPageStayAfterAContinuation() throws {
        var state = try loaded(page(
            total: 1, isExact: false, users: ["ada"], cursor: "fixture-topic-follower-cursor",
            positive: (1, ["river"]), negative: (1, ["sam"])
        ))
        let next = try XCTUnwrap(state.beginRequest())
        try state.finish(next, with: fixture("native.topics.follow-context.continuation-page"))

        XCTAssertEqual(state.users.map(\.username), ["ada", "grace", "linus"])
        XCTAssertEqual(state.positive?.users.map(\.username), ["river"])
        XCTAssertEqual(state.negative?.users.map(\.username), ["sam"])
        state.activate(nil)
        XCTAssertNil(state.positive)
        XCTAssertNil(state.negative)
    }

    func testEmptyPageWithCursorKeepsLooking() throws {
        var state = try loaded(page(total: 0, isExact: false, users: [], cursor: "opaque+/="))

        XCTAssertTrue(state.isVisible)
        XCTAssertEqual(state.shownCount, 0)
        XCTAssertTrue(state.canKeepLooking)
        XCTAssertEqual(state.beginRequest()?.after, "opaque+/=")
    }

    func testMergedPreviewStopsAtFivePeople() throws {
        var state = try loaded(page(total: 3, isExact: false, users: ["a", "b", "c"], cursor: "one"))
        let next = try XCTUnwrap(state.beginRequest())
        try state.finish(next, with: page(total: 3, isExact: false, users: ["d", "e", "f"], cursor: "two"))

        XCTAssertEqual(state.users.map(\.id), ["a", "b", "c", "d", "e"])
        XCTAssertEqual(state.shownCount, 6)
        XCTAssertFalse(state.canKeepLooking)
    }

    func testFailureKeepsWhatLoadedAndRetriesTheSameCursor() throws {
        var state = TopicFollowerPreviewState()
        state.activate(key)
        try state.fail(XCTUnwrap(state.beginRequest()))
        XCTAssertTrue(state.hasFailed)
        XCTAssertTrue(state.isVisible)

        let retry = try XCTUnwrap(state.beginRequest())
        XCTAssertNil(retry.after)
        try state.finish(retry, with: fixture("native.topics.follow-context.lower-bound-page"))
        XCTAssertFalse(state.hasFailed)

        try state.fail(XCTUnwrap(state.beginRequest()))
        XCTAssertEqual(state.users.map(\.username), ["ada"])
        XCTAssertTrue(state.canKeepLooking)
        XCTAssertEqual(state.beginRequest()?.after, "fixture-topic-follower-cursor")
    }

    func testResponsesForAPreviousTopicOrViewerAreDropped() throws {
        for newKey in [
            TopicFollowerPreviewState.Key(topicId: "topic-2", viewerId: "viewer-1"),
            TopicFollowerPreviewState.Key(topicId: "topic-1", viewerId: "viewer-2"),
            nil
        ] {
            var state = TopicFollowerPreviewState()
            state.activate(key)
            let stale = try XCTUnwrap(state.beginRequest())
            state.activate(newKey)
            let current = state.beginRequest()

            try state.finish(stale, with: fixture("native.topics.follow-context.exact-page"))
            state.fail(stale)

            XCTAssertFalse(state.hasPage)
            XCTAssertFalse(state.hasFailed)
            XCTAssertTrue(state.users.isEmpty)
            XCTAssertEqual(state.isLoading, current != nil)
        }
    }

    func testCancelledRequestCanBeAskedAgain() throws {
        var state = TopicFollowerPreviewState()
        state.activate(key)
        try state.cancel(XCTUnwrap(state.beginRequest()))

        XCTAssertFalse(state.hasFailed)
        XCTAssertNotNil(state.beginRequest())
    }

    func testEndpointSendsTheCursorOnlyWhenContinuing() {
        let first = Endpoint.topicFollowContext(idOrSlug: "a/b")
        XCTAssertEqual(first.path, "/api/v1/topics/a%2Fb/follow-context")
        XCTAssertTrue(first.queryItems.isEmpty)
        XCTAssertEqual(
            Endpoint.topicFollowContext(idOrSlug: "a", after: "opaque+/=").queryItems,
            [URLQueryItem(name: "after", value: "opaque+/=")]
        )
    }

    private func loaded(_ response: TopicFollowContextResponse) throws -> TopicFollowerPreviewState {
        var state = TopicFollowerPreviewState()
        state.activate(key)
        try state.finish(XCTUnwrap(state.beginRequest()), with: response)
        return state
    }

    private func fixture(_ id: String) throws -> TopicFollowContextResponse {
        try makeVouchaDecoder().decode(TopicFollowContextResponse.self, from: ApiFixtureLoader.data(id))
    }

    private func page(
        total: Int,
        isExact: Bool,
        users: [String],
        cursor: String?,
        positive: (total: Int, users: [String]) = (0, []),
        negative: (total: Int, users: [String]) = (0, [])
    ) throws -> TopicFollowContextResponse {
        let data = try replacingFollowers(in: ApiFixtureLoader.data("native.topics.follow-context.lower-bound-page")) {
            $0["total"] = total
            $0["total_is_exact"] = isExact
            $0["users"] = users.map { ["id": $0, "username": $0] }
            $0["next_cursor"] = cursor ?? NSNull()
        }
        var body = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
        for (key, group) in [("positive_by_following", positive), ("negative_by_following", negative)] {
            body[key] = ["total": group.total, "users": group.users.map { ["id": $0, "username": $0] }]
        }
        return try makeVouchaDecoder().decode(
            TopicFollowContextResponse.self,
            from: JSONSerialization.data(withJSONObject: body)
        )
    }

    private func replacingFollowers(in data: Data, _ change: (inout [String: Any]) -> Void) throws -> Data {
        var body = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
        var followers = try XCTUnwrap(body["following_topic_followers"] as? [String: Any])
        change(&followers)
        body["following_topic_followers"] = followers
        return try JSONSerialization.data(withJSONObject: body)
    }
}
