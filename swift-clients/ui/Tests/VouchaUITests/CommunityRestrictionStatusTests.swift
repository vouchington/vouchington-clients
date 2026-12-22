import Foundation
import ViewInspector
import VouchaAPI
@testable import VouchaFeatures
import VouchaLocalization
import VouchaModels
import VouchaTestSupport
import XCTest

@MainActor
final class CommunityRestrictionStatusTests: NativeRouteSurfaceViewModelTestCase {
    private let path = "/api/v1/communities/builders/restrictions"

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

    func testActiveIsTheDefaultAndSwitchingDropsRowsAndCursor() async throws {
        serve("web.communities.restrictions.active")
        let viewModel = try makeViewModel()
        await viewModel.load()

        XCTAssertEqual(viewModel.restrictionStatus, .active)
        XCTAssertEqual(viewModel.summary.rows.count, 2)
        XCTAssertEqual(lastQuery(), "status=active")

        serve("web.communities.restrictions.past")
        await viewModel.selectRestrictionStatus(.past)

        XCTAssertEqual(lastQuery(), "status=past")
        XCTAssertEqual(details(viewModel), ["Lifted · Brigading", "Expired"])
        XCTAssertFalse(viewModel.canLiftRestrictions)
        XCTAssertFalse(viewModel.showsNoPastRestrictions)
    }

    func testLateActiveResponseDoesNotReplaceThePastList() async throws {
        serve("web.communities.restrictions.active")
        CannedFeedURLProtocol.suspendResponse(path: path)
        let viewModel = try makeViewModel()
        let activeLoad = Task { await viewModel.load() }
        let suspended = await CannedFeedURLProtocol.waitForSuspendedResponse(path: path)
        XCTAssertTrue(suspended)

        serve("web.communities.restrictions.past")
        let pastLoad = Task { await viewModel.selectRestrictionStatus(.past) }
        let bothSuspended = await CannedFeedURLProtocol.waitForSuspendedResponse(path: path, minimumCount: 2)
        XCTAssertTrue(bothSuspended)
        CannedFeedURLProtocol.releaseNewestResponse(path: path)
        await pastLoad.value
        CannedFeedURLProtocol.releaseResponse(path: path)
        await activeLoad.value

        XCTAssertEqual(viewModel.restrictionStatus, .past)
        XCTAssertEqual(details(viewModel), ["Lifted · Brigading", "Expired"])
    }

    func testEmptyPastListSaysSoAndOffersNoLift() async throws {
        serve("web.communities.restrictions.default")
        let viewModel = try makeViewModel()
        await viewModel.load()
        XCTAssertFalse(viewModel.showsNoPastRestrictions)
        XCTAssertNoThrow(try CommunityRestrictionControls(viewModel: viewModel, isSignedIn: true, showSignIn: {})
            .inspect().find(button: "Lift"))

        await viewModel.selectRestrictionStatus(.past)

        XCTAssertTrue(viewModel.showsNoPastRestrictions)
        XCTAssertNoThrow(try CommunityRestrictionStatusPicker(viewModel: viewModel).inspect()
            .find(text: "No past restrictions."))
        XCTAssertThrowsError(try CommunityRestrictionControls(viewModel: viewModel, isSignedIn: true, showSignIn: {})
            .inspect().find(button: "Lift"))

        await viewModel.liftRestriction(restrictionId: "restriction-1")
        XCTAssertFalse(CannedFeedURLProtocol.capturedRequests.contains { $0.method == "DELETE" })
    }

    private func details(_ viewModel: CommunityDetailViewModel) -> [String] {
        viewModel.summary.rows.map { UiMessages.string($0.detail, locale: Locale(identifier: "en")) }
    }

    private func serve(_ fixtureId: String) {
        CannedFeedURLProtocol.handlers[path] = (ApiFixtureLoader.data(fixtureId), 200)
    }

    private func lastQuery() -> String? {
        CannedFeedURLProtocol.capturedRequests.last { $0.url.path == path }?.url.query
    }

    private func makeViewModel() throws -> CommunityDetailViewModel {
        try CommunityDetailViewModel(
            client: makeClient(), slug: "builders", initialTab: .restrictions, isAdministrator: true
        )
    }
}
