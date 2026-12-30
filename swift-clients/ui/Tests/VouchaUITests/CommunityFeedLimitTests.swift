import Foundation
import ViewInspector
@testable import VouchaFeatures
import VouchaLocalization
import XCTest

@MainActor
final class CommunityFeedLimitTests: NativeRouteSurfaceViewModelTestCase {
    private let path = "/api/v1/communities/builders/list-items/rss-feeds"

    func testFeedLimitAppearsOnSourceListWithoutRetryingOrDisplayingServerText() async throws {
        CannedFeedURLProtocol.handlers[path] = (
            Data(#"{"code":"community_list_feed_limit_reached","limit":17,"message":"internal"}"#.utf8), 422
        )
        let model = try CommunityDetailViewModel(
            client: makeClient(), slug: "builders", initialTab: .listSources, isAdministrator: true
        )
        let surface = CommunityWorkspaceSurface(viewModel: model)
        _ = try surface.inspect().find(CommunityListItemControls.self)
        await model.addListItem(itemType: .rssFeed, entityId: " feed-1 ")
        _ = try surface.inspect().find(text:
            "This list allows up to 17 feeds. Remove feeds until the list is below the limit, then try again."
        )
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["POST"])
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.map(\.path), [path])
        XCTAssertTrue(CannedFeedURLProtocol.capturedBodies.first??.contains(#""rss_feed_id":"feed-1""#) == true)
    }

    func testInvalidLimitStatusAndOtherListKindsKeepGenericFailure() async throws {
        let model = try CommunityDetailViewModel(client: makeClient(), slug: "builders")
        for (limit, status) in [("0", 422), ("null", 422), ("2", 409)] {
            CannedFeedURLProtocol.handlers[path] = (
                Data(#"{"code":"community_list_feed_limit_reached","limit":\#(limit)}"#.utf8), status
            )
            await model.addListItem(itemType: .rssFeed, entityId: "feed")
            XCTAssertEqual(model.state, .error(UiMessage(.nativeSwiftCommunityStatusActionFailed)))
        }
        CannedFeedURLProtocol.handlers["/api/v1/communities/builders/list-items/topics"] = (
            Data(#"{"code":"community_list_feed_limit_reached","limit":17}"#.utf8), 422
        )
        await model.addListItem(itemType: .topic, entityId: "topic")
        XCTAssertEqual(model.state, .error(UiMessage(.nativeSwiftCommunityStatusActionFailed)))
    }
}
