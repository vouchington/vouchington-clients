import Foundation
import ViewInspector
import VouchaAPI
@testable import VouchaFeatures
import VouchaModels
import XCTest

@MainActor
final class CommunityAutomodFlagVisibilityTests: NativeRouteSurfaceViewModelTestCase {
    func testModeratorCanOpenAutomodFlagReview() async throws {
        let panel = try await moderationPanel(role: "moderator")

        XCTAssertNoThrow(try panel.inspect().find(text: "Automod flags"))
    }

    func testMemberCannotInspectAutomodFlags() async throws {
        let panel = try await moderationPanel(role: "member")

        XCTAssertThrowsError(try panel.inspect().find(text: "Automod flags"))
    }

    private func moderationPanel(role: String) async throws -> CommunityDetailActionPanel {
        var response = try XCTUnwrap(
            JSONSerialization.jsonObject(with: ApiFixtureLoader.data("web.communities.show.default")) as? [String: Any]
        )
        response["membership"] = [
            "id": "membership-1",
            "community_id": "community-1",
            "user_id": "user-1",
            "role": role,
            "approved_by_id": NSNull(),
            "created_at": "2026-07-01T00:00:00Z",
            "updated_at": "2026-07-01T00:00:00Z",
            "removed_at": NSNull(),
            "removed_by_id": NSNull()
        ]
        CannedFeedURLProtocol.handlers["/api/v1/communities/test-community"] = try (
            JSONSerialization.data(withJSONObject: response), 200
        )
        let viewModel = CommunityDetailViewModel(client: nil, slug: "test-community", initialTab: .moderation)
        viewModel.communityDetail = try await makeClient().send(.community(idOrSlug: "test-community"))
        return CommunityDetailActionPanel(viewModel: viewModel, isSignedIn: true, showSignIn: {})
    }
}
