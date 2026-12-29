import ViewInspector
@testable import VouchaFeatures
import XCTest

@MainActor
final class NativeUserProfileListVisibilityTests: NativeRouteSurfaceViewModelTestCase {
    func testPublicProfileShowsOnlyAProvidedBlueskyHandle() async throws {
        let data = ApiFixtureLoader.data("native.users.profile.default")
        var body = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
        let route = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/user/alice"))
        let model = try NativeRouteSurfaceViewModel(entry: route.entry, client: makeClient(), routeMatch: route.match)
        let surface = NativeUserProfileSurface(
            entry: route.entry, viewModel: model, isSignedIn: false, turnstileSiteKey: nil,
            showSignIn: {}, onNavigate: { _ in }
        )
        for linked in [true, false] {
            body["bluesky_account"] = linked ? ["handle": " @alice.example ", "did": "did:plc:test"] as Any : NSNull()
            CannedFeedURLProtocol.handlers["/api/v1/users/alice"] = try (
                JSONSerialization.data(withJSONObject: body),
                200
            )
            model.state = .idle
            await model.load()
            XCTAssertNotNil(model.userProfile.header)
            XCTAssertThrowsError(try surface.inspect().find(text: "did:plc:test"))
            if linked {
                XCTAssertNoThrow(try surface.inspect().find(text: "@alice.example"))
            } else {
                XCTAssertThrowsError(try surface.inspect().find(text: "@alice.example"))
            }
        }
    }

    func testRestrictedFixtureHidesDeniedTabsEvenOnTheSelected404Route() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/users/restricted"] = (
            ApiFixtureLoader.data("native.users.profile.restricted"), 200
        )
        CannedFeedURLProtocol.handlers["/api/v1/users/user-restricted/users/following"] = (
            Data(#"{"error":"User not found"}"#.utf8), 404
        )
        let route = try XCTUnwrap(
            NativeRouteCatalog.matchingRoute(for: "/user/restricted/users/following")
        )
        let viewModel = try NativeRouteSurfaceViewModel(
            entry: route.entry,
            client: makeClient(),
            routeMatch: route.match
        )

        await viewModel.load()

        let profile = try XCTUnwrap(viewModel.userProfile.header)
        let surface = NativeUserProfileSurface(
            entry: route.entry,
            viewModel: viewModel,
            isSignedIn: false,
            turnstileSiteKey: nil,
            showSignIn: {},
            onNavigate: { _ in }
        )
        let tabs = surface.visiblePrimaryTabs(profile)
        XCTAssertEqual(
            Array(tabs.map(\.title).dropLast()),
            [.nativeSwiftProfileOverview, .nativeSwiftNavigationTitlesPosts]
        )
        for title in ["Friends", "Following", "Followers", "Topics", "Sources", "Communities"] {
            XCTAssertThrowsError(try surface.inspect().find(button: title))
        }
        guard case .error = viewModel.state else {
            return XCTFail("Expected the restricted collection request to fail")
        }
    }

    func testDeniedListsStayHiddenWithPositiveCountsAndSelectedSources() async throws {
        let surface = try await restrictedSurface(path: "/user/alice/rss-feeds/following")
        XCTAssertNoThrow(try surface.inspect().find(button: "Posts"))
        for title in ["Topics", "Sources", "Communities", "News", "Podcasts", "Videos", "All"] {
            XCTAssertThrowsError(try surface.inspect().find(button: title))
        }
    }

    func testFriendsNavigatesToPermittedFollowersOnly() async throws {
        var navigation: [String] = []
        let surface = try await restrictedSurface(path: "/user/alice/users/following") { navigation.append($0) }
        XCTAssertThrowsError(try surface.inspect().find(button: "Following"))
        try surface.inspect().find(button: "Friends").tap()
        try surface.inspect().find(button: "Followers").tap()
        XCTAssertEqual(navigation, ["/user/alice/users/followers", "/user/alice/users/followers"])
    }

    private func restrictedSurface(
        path: String,
        navigate: @escaping (String) -> Void = { _ in }
    ) async throws -> NativeUserProfileSurface {
        let data = ApiFixtureLoader.data("native.users.profile.default")
        var profile = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
        var metrics = try XCTUnwrap(profile["user_metrics"] as? [String: Any])
        metrics["lists_visible"] = [
            "users_following": false, "users_followers": true, "rss_feeds_following": false,
            "topics_following": false, "communities_member": false
        ]
        profile["user_metrics"] = metrics
        CannedFeedURLProtocol.handlers["/api/v1/users/alice"] = try (
            JSONSerialization.data(withJSONObject: profile),
            200
        )
        CannedFeedURLProtocol.handlers["/api/v1/users/user-abc/users/following"] = (Data(), 404)
        CannedFeedURLProtocol.handlers["/api/v1/users/user-abc/rss-feeds/following"] = (Data(), 404)
        let route = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: path))
        let model = try NativeRouteSurfaceViewModel(entry: route.entry, client: makeClient(), routeMatch: route.match)
        await model.load()
        return NativeUserProfileSurface(
            entry: route.entry, viewModel: model, isSignedIn: false, turnstileSiteKey: nil,
            showSignIn: {}, onNavigate: navigate
        )
    }
}
