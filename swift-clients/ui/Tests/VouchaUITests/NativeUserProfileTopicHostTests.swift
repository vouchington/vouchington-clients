import Foundation
import ViewInspector
import VouchaAPI
import VouchaCore
import VouchaDesignSystem
@testable import VouchaFeatures
import XCTest

@MainActor
final class NativeUserProfileTopicHostTests: NativeRouteSurfaceViewModelTestCase {
    func testProfileTopicLogoUsesActiveClientsImageHostUntilWithheld() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/users/alice"] = (
            ApiFixtureLoader.data("native.users.profile.default"), 200
        )
        CannedFeedURLProtocol.handlers["/api/v1/users/user-abc/topics/following"] = (
            ApiFixtureLoader.data("native.users.profile.topics-following.first-page"), 200
        )
        let config = try AppConfig(
            baseURL: XCTUnwrap(URL(string: "http://localhost:2999")),
            imageBaseURL: XCTUnwrap(URL(string: "https://images.self-hosted.test"))
        )
        let client = APIClient(
            config: config,
            cookieStorage: HTTPCookieStorage(),
            protocolClasses: [CannedFeedURLProtocol.self]
        )
        let route = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/user/alice/topics/following"))
        let viewModel = NativeRouteSurfaceViewModel(
            entry: route.entry, client: client, routeMatch: route.match
        )
        await viewModel.load()
        let surface = NativeUserProfileSurface(
            entry: route.entry,
            viewModel: viewModel,
            isSignedIn: true,
            turnstileSiteKey: nil,
            showSignIn: {},
            onNavigate: { _ in }
        )

        let row = try surface.inspect().find(viewWithAccessibilityIdentifier: "public-profile-topic-row")
        let image = try row.find(ViewType.View<AsyncImageView>.self)
        XCTAssertEqual(
            try image.actualView().resolvedURLString,
            "https://images.self-hosted.test/images/placements/00000000-0000-7000-8000-000000000306/3/00000000-0000-7000-8000-000000000205?w=80"
        )
        XCTAssertTrue(try image.accessibilityHidden())
        XCTAssertNoThrow(try row.find(text: "Test Topic"))

        let data = ApiFixtureLoader.data("native.users.profile.topics-following.first-page")
        var page = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
        var items = try XCTUnwrap(page["results"] as? [[String: Any]])
        items[0]["logo_image_placement"] = NSNull()
        page["results"] = items
        page["page_info"] = ["has_next_page": false]
        CannedFeedURLProtocol.handlers["/api/v1/users/user-abc/topics/following"] = try (
            JSONSerialization.data(withJSONObject: page), 200
        )
        await viewModel.loadMoreUserProfileRows()

        let updated = try surface.inspect().find(viewWithAccessibilityIdentifier: "public-profile-topic-row")
        XCTAssertNoThrow(try updated.find(text: "Test Topic"))
        XCTAssertTrue(updated.findAll(ViewType.View<AsyncImageView>.self).isEmpty)
    }
}
