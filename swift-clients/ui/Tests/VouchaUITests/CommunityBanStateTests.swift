import Foundation
import Observation
import ViewInspector
@testable import VouchaFeatures
import VouchaLocalization
import VouchaModels
import VouchaTestSupport
import XCTest

@MainActor
final class CommunityBanStateTests: NativeRouteSurfaceViewModelTestCase {
    private struct Ban {
        let id: String
        var expires: TimeInterval?
        var lifted: TimeInterval?
    }

    private let userId = "00000000-0000-7000-8000-000000000904"
    private let base = "/api/v1/communities/builders/bans"
    private let day: TimeInterval = 86_400
    private let clock = CommunityBanTestClock()

    /// Offsets are seconds from the clock's start.
    private var everyState: [Ban] {
        [
            Ban(id: "no-expiry"),
            Ban(id: "expires-later", expires: day),
            Ban(id: "lifted", lifted: -day),
            Ban(id: "lifted-past-expiry", expires: -2 * day, lifted: -day),
            Ban(id: "expired", expires: -day),
            Ban(id: "expires-now", expires: 0)
        ]
    }

    override func setUp() {
        super.setUp()
        CannedFeedURLProtocol.handlers["/api/v1/communities/builders"] = (
            ApiFixtureLoader.data("web.communities.show.default"), 200
        )
        CannedFeedURLProtocol.handlers["/api/v1/communities/builders/list-items/counts"] = (
            ApiFixtureLoader.data("web.communities.list-items.counts.default"), 200
        )
        CannedFeedURLProtocol.handlers["/api/v1/communities/builders/moderator-vacation"] = (
            ApiFixtureLoader.data("web.communities.moderator-vacation.default"), 200
        )
    }

    func testBansTabRowsShowOneStateOnEveryPage() async throws {
        let model = try makeViewModel()
        let start = clock.now
        let expected = [
            "Active · No expiry",
            "Active · Expires \(shown(start + day))",
            "Lifted · \(shown(start - day))",
            "Lifted · \(shown(start - day))",
            "Expired · \(shown(start - day))",
            "Expired · \(shown(start))"
        ]
        try serve(base, everyState)

        let first = try await model.loadBansRows(client: makeClient(), after: nil)
        let later = try await model.loadBansRows(client: makeClient(), after: "later")

        XCTAssertEqual(first.items.map(\.row.detail), expected)
        XCTAssertEqual(later.items.map(\.row.detail), expected)
    }

    func testOnlyAnActiveBanCanBeLifted() async throws {
        let model = try makeViewModel()
        try serve(base, everyState)
        await model.loadBanHistory()

        XCTAssertEqual(
            model.banHistory.map { model.banState($0) },
            [.active, .active, .lifted, .lifted, .expired, .expired]
        )
        let view = CommunityBanManagementControls(viewModel: model)
        XCTAssertEqual(try liftButtons(view), 2)
        XCTAssertNoThrow(try view.inspect().find(text: "Lifted"))
        XCTAssertNoThrow(try view.inspect().find(text: "Expired"))

        for ban in everyState.dropFirst(2) {
            await model.liftBan(banId: ban.id)
        }
        XCTAssertEqual(liftRequests(), [])
        await model.liftBan(banId: "no-expiry")
        await model.liftBan(banId: "expires-later")
        XCTAssertEqual(liftRequests(), [base + "/no-expiry", base + "/expires-later"])
    }

    func testLiftAllIsOfferedOnlyWhileAListedBanIsActive() async throws {
        let model = try makeViewModel()
        let view = CommunityBanManagementControls(viewModel: model)
        let liftAll = uiEnglish(.moderationCommunityBansLiftAll)

        try serve(base + "/users/" + userId, Array(everyState.dropFirst(2)))
        await model.loadActiveBans(userId: userId)
        XCTAssertThrowsError(try view.inspect().find(button: liftAll))
        XCTAssertFalse(model.requestLiftAllBans(userId: userId))
        XCTAssertNil(model.pendingLiftAllUserId)

        try serve(base + "/users/" + userId, everyState)
        await model.loadActiveBans(userId: userId)
        XCTAssertNoThrow(try view.inspect().find(button: liftAll))
        XCTAssertTrue(model.requestLiftAllBans(userId: userId))
        XCTAssertEqual(model.pendingLiftAllUserId, userId)
    }

    func testABanThatRunsOutWhileListedIsRefusedAndRedrawn() async throws {
        let model = try makeViewModel()
        try serve(base, [Ban(id: "short", expires: day)])
        try serve(base + "/users/" + userId, [Ban(id: "short", expires: day)])
        await model.load()
        await model.loadBanHistory()
        await model.loadActiveBans(userId: userId)
        XCTAssertTrue(model.requestLiftAllBans(userId: userId))
        let ban = try XCTUnwrap(model.banHistory.first)
        let expired = "Expired · \(shown(clock.now + day))"

        clock.advance(by: day)
        let redrawn = expectation(description: "views read the ban state again")
        withObservationTracking {
            _ = model.banState(ban)
        } onChange: {
            redrawn.fulfill()
        }
        await model.confirmLiftAllBans()

        await fulfillment(of: [redrawn], timeout: 1)
        XCTAssertEqual(model.summary.rows.map(\.detail), [expired])
        XCTAssertEqual(model.banState(ban), .expired)
        await model.liftBan(banId: "short")
        XCTAssertFalse(model.requestLiftAllBans(userId: userId))
        XCTAssertEqual(liftRequests(), [])
    }

    func testLoadingALaterPageRewordsAnEarlierBanThatRanOut() async throws {
        let model = try makeViewModel()
        try serve(base, [Ban(id: "short", expires: day)], next: "next")
        await model.load()
        let ended = clock.now + day
        XCTAssertEqual(model.summary.rows.map(\.detail), ["Active · Expires \(shown(ended))"])

        clock.advance(by: 2 * day)
        try serve(base, [Ban(id: "no-expiry")])
        await model.loadMoreRows()

        XCTAssertEqual(model.summary.rows.map(\.detail), ["Expired · \(shown(ended))", "Active · No expiry"])
    }

    private func makeViewModel() throws -> CommunityDetailViewModel {
        let clock = clock
        return try CommunityDetailViewModel(
            client: makeClient(), slug: "builders", initialTab: .bans, isAdministrator: true,
            now: { clock.now }
        )
    }

    /// Serves the fixture's one ban once for each case, with offsets from the clock's start.
    private func serve(_ path: String, _ bans: [Ban], next: String? = nil) throws {
        let data = ApiFixtureLoader.data("native.communities.bans.active.default")
        var root = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
        let template = try XCTUnwrap((root["community_bans"] as? [String: [String: Any]])?.values.first)
        let start = CommunityBanTestClock().now
        let time = { (offset: TimeInterval?) -> Any in
            offset.map { ISO8601DateFormatter().string(from: start + $0) } ?? NSNull()
        }
        root["community_bans"] = Dictionary(uniqueKeysWithValues: bans.map { ban -> (String, [String: Any]) in
            var object = template
            object["id"] = ban.id
            object["expires_at"] = time(ban.expires)
            object["lifted_at"] = time(ban.lifted)
            return (ban.id, object)
        })
        root["results"] = bans.map { ["id": $0.id] }
        var pageInfo: [String: Any] = ["has_next_page": next != nil]
        pageInfo["end_cursor"] = next ?? NSNull()
        root["page_info"] = pageInfo
        CannedFeedURLProtocol.handlers[path] = try (JSONSerialization.data(withJSONObject: root), 200)
    }

    private func shown(_ date: Date) -> String {
        UiMessages.string(
            UiVerbatimText.message(
                .nativeSwiftRouteSurfaceDateValue,
                dateParameters: ["date": .init(date, dateStyle: .numeric)]
            ),
            locale: .english
        )
    }

    private func liftButtons(_ view: CommunityBanManagementControls) throws -> Int {
        let title = uiEnglish(.nativeSwiftCommunityActionsLiftBan)
        return try view.inspect().findAll(ViewType.Button.self).filter {
            (try? $0.labelView().text().string()) == title
        }.count
    }

    private func liftRequests() -> [String] {
        CannedFeedURLProtocol.capturedRequests.filter { $0.method != "GET" }.map(\.url.path)
    }
}
