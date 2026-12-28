import Foundation
import ViewInspector
@testable import VouchaAPI
import VouchaCore
import VouchaDesignSystem
@testable import VouchaFeatures
import VouchaModels
import XCTest

@MainActor
final class NativeUserProfileAvatarHostTests: NativeRouteSurfaceViewModelTestCase {
    private let placementPath =
        "/images/placements/00000000-0000-7000-8000-000000000301/2/00000000-0000-7000-8000-000000000201"

    func testHeaderAvatarAndLinkImageFollowTheActiveClientImageHost() async throws {
        for host in ["https://images.self-hosted.test", "https://replacement-images.test"] {
            let surface = try await loadSurface(imageHost: host, mutate: { _ in })

            let avatar = try surface.inspect().find(Avatar.self).actualView()
            XCTAssertEqual(avatar.imageURL, "\(host)\(placementPath)?w=144")
            let link = try surface.inspect().find(ProfileLinkPlacementImage.self).actualView()
            XCTAssertEqual(
                link.url.absoluteString,
                "\(host)/images/placements/00000000-0000-7000-8000-000000000302/1/00000000-0000-7000-8000-000000000202?w=48"
            )
        }
    }

    func testMissingWithheldAndAnonymousAvatarsNeverFallBackToLegacyImageIds() async throws {
        let missing = try await loadSurface(imageHost: "https://images.test") { user in
            user["profile_image_id"] = NSNull()
            user["profile_image_placement"] = NSNull()
        }
        XCTAssertNil(try missing.inspect().find(Avatar.self).actualView().imageURL)

        let withheld = try await loadSurface(imageHost: "https://images.test") { user in
            user["profile_image_id"] = "00000000-0000-7000-8000-000000000201"
            user["profile_image_placement"] = NSNull()
        }
        let withheldAvatar = try withheld.inspect().find(Avatar.self).actualView()
        XCTAssertNil(withheldAvatar.imageURL, "Legacy image IDs must not be used as avatar URLs")
        XCTAssertEqual(withheldAvatar.username, "alice")

        let anonymous = try await loadSurface(imageHost: "https://images.test") { user in
            user["username"] = NSNull()
            user["profile_image_id"] = NSNull()
            user["profile_image_placement"] = NSNull()
        }
        let anonymousAvatar = try anonymous.inspect().find(Avatar.self).actualView()
        XCTAssertNil(anonymousAvatar.imageURL)
        XCTAssertEqual(anonymousAvatar.username, "")
    }

    func testOverlappingRelationshipPageHidesWithheldAvatar() async throws {
        for scope in ["following", "followers"] {
            let data = ApiFixtureLoader.data("swift.users.\(scope).default")
            var page = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
            page["page_info"] = ["has_next_page": true, "end_cursor": "cursor"]
            let first = try JSONSerialization.data(withJSONObject: page)
            var users = try XCTUnwrap(page["results"] as? [[String: Any]])
            users[0]["profile_image_placement"] = NSNull()
            page["results"] = users
            page["page_info"] = ["has_next_page": false]
            CannedFeedURLProtocol.queuedHandlers["/api/v1/users/user-abc/users/\(scope)"] = try [
                (first, 200, 0), (JSONSerialization.data(withJSONObject: page), 200, 0)
            ]
            let surface = try await loadSurface(
                imageHost: "https://images.test", path: "/user/alice/users/\(scope)", mutate: { _ in }
            )
            func avatar() throws -> Avatar {
                try surface.inspect().find(viewWithAccessibilityIdentifier: "public-profile-user-row")
                    .find(Avatar.self).actualView()
            }
            XCTAssertEqual(try avatar().imageURL, "https://images.test\(placementPath)?w=96")
            await surface.viewModel.loadMoreUserProfileRows()
            XCTAssertNil(try avatar().imageURL)
            XCTAssertEqual(try avatar().username, "Friendly User")
        }
    }

    func testCommunityMembershipRefreshKeepsTheNameAndRemovesAWithheldAvatar() async throws {
        let data = ApiFixtureLoader.data("native.users.profile.communities-member.first-page")
        var page = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
        let detail = try XCTUnwrap(JSONSerialization.jsonObject(
            with: ApiFixtureLoader.data("web.communities.show.default")
        ) as? [String: Any])
        var community = try XCTUnwrap(detail["community"] as? [String: Any])
        page["results"] = [community]
        let first = try JSONSerialization.data(withJSONObject: page)
        community["profile_image_placement"] = NSNull()
        page["results"] = [community]
        page["page_info"] = ["has_next_page": false]
        CannedFeedURLProtocol.queuedHandlers["/api/v1/users/user-abc/communities/member"] = try [
            (first, 200, 0), (JSONSerialization.data(withJSONObject: page), 200, 0)
        ]
        let surface = try await loadSurface(
            imageHost: "https://images.test", path: "/user/alice/communities/member", mutate: { _ in }
        )
        let avatar = try surface.inspect().find(CommunityPlacementAvatar.self).actualView()
        XCTAssertEqual(
            avatar.url,
            "https://images.test/images/placements/00000000-0000-7000-8000-000000000304/2/00000000-0000-7000-8000-000000000203?w=96"
        )
        await surface.viewModel.loadMoreUserProfileRows()
        XCTAssertNil(try surface.inspect().find(CommunityPlacementAvatar.self).actualView().url)
        XCTAssertNoThrow(try surface.inspect().find(text: "Test Community"))
    }

    func testSettingsAvatarUsesIdentityClientsImageHost() throws {
        let config = try AppConfig(
            baseURL: XCTUnwrap(URL(string: "http://localhost:2999")),
            imageBaseURL: XCTUnwrap(URL(string: "https://settings-images.test"))
        )
        let client = APIClient(config: config, cookieStorage: HTTPCookieStorage(), bootstrapSession: false)
        let model = SettingsViewModel(client: client)
        model.identity = try APIClient.makeDecoder().decode(
            IdentityResponse.self, from: ApiFixtureLoader.data("swift.my.identity.default")
        ).identity
        model.profileImageId = try XCTUnwrap(model.identity?.profileImageId)
        let settings = SettingsSurface(viewModel: model)
        let avatar = try settings.identitySection.inspect().find(Avatar.self).actualView()
        XCTAssertEqual(avatar.imageURL, "https://settings-images.test\(placementPath)?w=96")
        model.profileImageId = ""
        XCTAssertNil(try settings.identitySection.inspect().find(Avatar.self).actualView().imageURL)
    }

    private func loadSurface(
        imageHost: String,
        path: String = "/user/alice",
        mutate: (inout [String: Any]) -> Void
    ) async throws -> NativeUserProfileSurface {
        var root = try XCTUnwrap(JSONSerialization.jsonObject(
            with: ApiFixtureLoader.data("native.users.profile.default")
        ) as? [String: Any])
        var user = try XCTUnwrap(root["user"] as? [String: Any])
        mutate(&user)
        root["user"] = user
        let body = try JSONSerialization.data(withJSONObject: root)
        CannedFeedURLProtocol.handlers["/api/v1/users/alice"] = (body, 200)
        let config = try AppConfig(
            baseURL: XCTUnwrap(URL(string: "http://localhost:2999")),
            imageBaseURL: XCTUnwrap(URL(string: imageHost))
        )
        let client = APIClient(
            config: config,
            cookieStorage: HTTPCookieStorage(),
            protocolClasses: [CannedFeedURLProtocol.self]
        )
        let route = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: path))
        let viewModel = NativeRouteSurfaceViewModel(entry: route.entry, client: client, routeMatch: route.match)
        await viewModel.load()
        return NativeUserProfileSurface(
            entry: route.entry,
            viewModel: viewModel,
            isSignedIn: false,
            turnstileSiteKey: nil,
            showSignIn: {},
            onNavigate: { _ in }
        )
    }
}
