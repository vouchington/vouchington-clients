import Foundation
import ViewInspector
@testable import VouchaFeatures
import XCTest

@MainActor
final class CommunityPersonalBanTests: NativeRouteSurfaceViewModelTestCase {
    func testCommunityDetailReplacesJoinWithPersonalBansUntilBanClears() async throws {
        let path = "/api/v1/communities/test-community"
        let fixture = ApiFixtureLoader.data("web.communities.show.default")
        var detail = try XCTUnwrap(JSONSerialization.jsonObject(with: fixture) as? [String: Any])
        detail["has_active_ban"] = true
        CannedFeedURLProtocol.handlers[path] = try (JSONSerialization.data(withJSONObject: detail), 200)
        CannedFeedURLProtocol.handlers[path + "/list-items/counts"] = (
            ApiFixtureLoader.data("web.communities.list-items.counts.default"), 200
        )
        CannedFeedURLProtocol.handlers[path + "/posts"] = (ApiFixtureLoader.data("web.communities.posts.default"), 200)
        let model = try CommunityDetailViewModel(client: makeClient(), slug: "test-community")
        var target: String?
        let surface = CommunityWorkspaceSurface(viewModel: model, onNavigate: { target = $0 })
        await model.load()
        XCTAssertEqual(model.state, .loaded)
        XCTAssertThrowsError(try surface.inspect().find(button: "Join"))
        try surface.inspect().find(button: "Bans").tap()
        XCTAssertEqual(MemberAppealsRoute(path: target), .bans)
        await model.join()
        XCTAssertFalse(CannedFeedURLProtocol.capturedMethods.contains("POST"))

        CannedFeedURLProtocol.handlers[path] = (fixture, 200)
        await model.load()
        XCTAssertNoThrow(try surface.inspect().find(button: "Join"))
        XCTAssertThrowsError(try surface.inspect().find(button: "Bans"))
    }

    func testDirectoryMatchesBanByIDAndClearsItOnAnOverlappingPage() async throws {
        let fixture = ApiFixtureLoader.data("entity-provenance.communities")
        var page = try XCTUnwrap(JSONSerialization.jsonObject(with: fixture) as? [String: Any])
        page["active_ban_community_ids"] = ["community-1-mcp"]
        page["page_info"] = ["has_next_page": true, "end_cursor": "cursor"]
        CannedFeedURLProtocol.queuedHandlers["/api/v1/communities"] = try [
            (JSONSerialization.data(withJSONObject: page), 200, 0), (fixture, 200, 0)
        ]
        let model = try CommunityBrowseViewModel(client: makeClient())
        var target: String?
        let surface = CommunityBrowseSurface(viewModel: model, onNavigate: { target = $0 })
        await model.load()
        XCTAssertEqual(model.rows.filter(\.hasActiveBan).map(\.id), ["community-1-mcp"])
        try surface.inspect().find(button: "Bans").tap()
        XCTAssertEqual(MemberAppealsRoute(path: target), .bans)
        let signedOut = CommunityBrowseSurface(viewModel: model, isSignedIn: false)
        XCTAssertThrowsError(try signedOut.inspect().find(button: "Bans"))

        await model.loadNextPage()
        XCTAssertThrowsError(try surface.inspect().find(button: "Bans"))
    }

    func testChangingMemberReplacesBothCommunityScreens() throws {
        let match = NativeRouteMatch(
            path: "/communities/test-community",
            template: "/communities/:slug",
            params: ["slug": "test-community"]
        )
        func screen(_ user: String, _ route: NativeRouteMatch?) -> CommunitySurface {
            CommunitySurface(client: nil, routeMatch: route, currentUserId: user, turnstileSiteKey: nil)
        }
        XCTAssertNotEqual(
            try screen("a", match).inspect().find(CommunityWorkspaceSurface.self).id() as? String,
            try screen("b", match).inspect().find(CommunityWorkspaceSurface.self).id() as? String
        )
        XCTAssertNotEqual(
            try screen("a", nil).inspect().find(CommunityBrowseSurface.self).id() as? String,
            try screen("b", nil).inspect().find(CommunityBrowseSurface.self).id() as? String
        )
    }
}
