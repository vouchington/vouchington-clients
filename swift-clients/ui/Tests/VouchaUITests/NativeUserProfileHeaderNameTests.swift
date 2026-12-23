import Foundation
import ViewInspector
@testable import VouchaFeatures
import XCTest

@MainActor
final class NativeUserProfileHeaderNameTests: NativeRouteSurfaceViewModelTestCase {
    func testHeaderForAnAccountWithoutAnyNameNeverShowsItsId() async throws {
        var root = try XCTUnwrap(JSONSerialization.jsonObject(
            with: ApiFixtureLoader.data("native.users.profile.default")
        ) as? [String: Any])
        var user = try XCTUnwrap(root["user"] as? [String: Any])
        let id = try XCTUnwrap(user["id"] as? String)
        user["username"] = NSNull()
        user["display_account"] = NSNull()
        user["verified_display_name"] = NSNull()
        root["user"] = user
        CannedFeedURLProtocol.handlers["/api/v1/users/\(id)"] = try (
            JSONSerialization.data(withJSONObject: root), 200
        )
        let route = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/user/\(id)"))
        let viewModel = try NativeRouteSurfaceViewModel(
            entry: route.entry, client: makeClient(), routeMatch: route.match
        )
        await viewModel.load()
        let sut = NativeUserProfileSurface(
            entry: route.entry,
            viewModel: viewModel,
            isSignedIn: true,
            turnstileSiteKey: nil,
            showSignIn: {},
            onNavigate: { _ in }
        )

        XCTAssertNoThrow(try sut.inspect().find(text: "Deleted user"))
        XCTAssertThrowsError(try sut.inspect().find(text: id))
    }
}
