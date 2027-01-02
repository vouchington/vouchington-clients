import Foundation
import ViewInspector
@testable import VouchaAPI
import VouchaDesignSystem
@testable import VouchaFeatures
import VouchaModels
import XCTest

@MainActor
final class NativeUserProfileSharesTests: NativeRouteSurfaceViewModelTestCase {
    private let pagePath = "/api/v1/users/user-abc/shares"
    private let post = "70000000-0000-7000-8000-000000005541"
    private let distribution = "70000000-0000-7000-8000-000000005542"
    private let article = "70000000-0000-7000-8000-000000005543"
    private let articleDistribution = "70000000-0000-7000-8000-000000005544"

    private func page(
        _ audience: String = "everyone", next: Bool = false, news: Bool = false, empty: Bool = false,
        cursor: String = "opaque+/="
    ) throws -> Data {
        var row: [String: Any] = [
            "id": news ? articleDistribution : distribution,
            "entity_id": news ? article : post,
            "entity_type": news ? "rss_feed_item" : "post",
            "shared_at": "2026-05-12T10:00:00Z",
            "title": news ? "Article" : "A review",
            "note": news ? NSNull() : "Worth reading" as Any
        ]
        if !news { row["post_type"] = "review" }
        return try JSONSerialization.data(withJSONObject: [
            "shares_visibility": audience,
            "results": empty ? [] : [row],
            "page_info": ["has_next_page": next, "end_cursor": next ? cursor as Any : NSNull()]
        ])
    }

    func testSharedDestinationsNeverTrustRetiredPathsOrRouteUnsupportedPosts() throws {
        func target(_ type: String?, entity: String = "post", id: String? = nil) throws -> String? {
            var fields = [
                "title": "Example", "entity_id": id ?? post, "entity_type": entity,
                "path": "https://example.test/untrusted"
            ]
            fields["post_type"] = type
            let data = try JSONSerialization.data(withJSONObject: fields)
            let source = try APIClient.makeDecoder().decode(UserProfileShare.Source.self, from: data)
            return NativeUserProfileNavigationTarget.share(source)
        }
        XCTAssertEqual(try target("blog_post"), "/blog-post/\(post)")
        XCTAssertNil(try target("comment"))
        XCTAssertNil(try target(nil))
        XCTAssertNil(try target("review", id: "../other"))
        XCTAssertNil(try target("story", entity: "rss_feed_item"))
    }

    private func load(
        _ data: Data, viewer: String? = nil, restricted: Bool = false,
        isStaffViewer: Bool = false, hideDownCount: Bool = false,
        navigate: @escaping (String) -> Void = { _ in }
    ) async throws -> NativeUserProfileSurface {
        let name = restricted ? "restricted" : "alice"
        let fixture = restricted ? "native.users.profile.restricted" : "native.users.profile.default"
        CannedFeedURLProtocol.handlers["/api/v1/users/" + name] = (ApiFixtureLoader.data(fixture), 200)
        CannedFeedURLProtocol.handlers[pagePath] = (data, 200)
        let route = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/user/\(name)/shared"))
        let model = try NativeRouteSurfaceViewModel(
            entry: route.entry, client: makeClient(), routeMatch: route.match,
            isSignedIn: viewer != nil, currentUserId: viewer
        )
        await model.load()
        return NativeUserProfileSurface(
            entry: route.entry, viewModel: model, isSignedIn: viewer != nil, currentUserId: viewer,
            isStaffViewer: isStaffViewer, hideDownCount: hideDownCount,
            turnstileSiteKey: nil, showSignIn: {}, onNavigate: navigate
        )
    }

    func testHydratedSourceKeepsNoteAndOpensTheOriginalDistributionTarget() async throws {
        var wire = try XCTUnwrap(JSONSerialization.jsonObject(with: page()) as? [String: Any])
        let fixture = try XCTUnwrap(JSONSerialization.jsonObject(
            with: ApiFixtureLoader.data("native.list-items.default")
        ) as? [String: Any])
        var hydrated = try XCTUnwrap((fixture["posts"] as? [String: [String: Any]])?["post-1"])
        hydrated["id"] = post
        wire["posts"] = [post: hydrated]
        var target: String?
        let surface = try await load(
            JSONSerialization.data(withJSONObject: wire), viewer: "moderator", isStaffViewer: true, hideDownCount: true
        ) { target = $0 }
        let rendered = try surface.inspect()
        XCTAssertNoThrow(try rendered.find(text: "Worth reading"))
        let card = try rendered.find(PostCard.self)
        XCTAssertEqual(try card.actualView().post.title, "Comment thread fixture")
        XCTAssertTrue(try card.actualView().hideDownCount)
        XCTAssertTrue(try card.actualView().isStaffViewer)
        try card.find(ViewType.Button.self, relation: .parent).tap()
        XCTAssertEqual(target, "/review/\(post)")
    }

    func testPublicDiscoveryAndOpaqueContinuationUseCanonicalUserAndEntityRoutes() async throws {
        var opened: [String] = []
        let surface = try await load(page(next: true)) { opened.append($0) }
        let model = surface.viewModel
        let header = try XCTUnwrap(model.userProfile.header)
        let tab = try XCTUnwrap(surface.visiblePrimaryTabs(header).first { $0.title == .sharedProfileShares })
        XCTAssertEqual(tab.path, "/user/alice/shared")
        XCTAssertTrue(tab.selected)
        XCTAssertEqual(model.publicShareFeed?.absoluteString, "http://localhost:2999/rss/users/user-abc/shared")
        _ = try surface.inspect().find(viewWithAccessibilityIdentifier: "public-profile-shared-rss")
        _ = try surface.inspect().find(text: "Worth reading")
        try surface.inspect().find(button: "A review").tap()
        XCTAssertThrowsError(try surface.inspect().find(button: "Delete share"))
        CannedFeedURLProtocol.handlers[pagePath] = try (page("followers", news: true), 200)
        await model.loadMoreUserProfileRows()
        let request = try XCTUnwrap(CannedFeedURLProtocol.capturedURLs.last { $0.path == pagePath })
        let query = URLComponents(url: request, resolvingAgainstBaseURL: false)?.queryItems
        XCTAssertEqual(query?.first { $0.name == "limit" }?.value, "25")
        XCTAssertEqual(query?.first { $0.name == "after" }?.value, "opaque+/=")
        XCTAssertNil(model.publicShareFeed)
        XCTAssertFalse(model.userProfile.pagination.hasMore)
        try surface.inspect().find(button: "Article").tap()
        XCTAssertEqual(opened, ["/review/\(post)", "/news?rss_item=\(article)"])
        XCTAssertEqual(model.userProfile.collection.paginationItems.map(\.id), [distribution, articleDistribution])
    }

    func testPublicFeedRemainsDiscoverableWithAnEmptyPage() async throws {
        let surface = try await load(page(empty: true))
        XCTAssertTrue(surface.viewModel.userProfile.collection.isEmpty)
        _ = try surface.inspect().find(viewWithAccessibilityIdentifier: "public-profile-shared-rss")
        _ = try surface.inspect().find(text: "No results")
    }

    func testEmptyPageOnlyShowsNoResultsAfterTheFinalCursor() async throws {
        let surface = try await load(page(next: true, empty: true))
        XCTAssertThrowsError(try surface.inspect().find(text: "No results"))
        XCTAssertNoThrow(try surface.inspect().find(button: "Load more"))
        CannedFeedURLProtocol.handlers[pagePath] = try (page(empty: true), 200)
        await surface.viewModel.loadMoreUserProfileRows()
        XCTAssertNoThrow(try surface.inspect().find(text: "No results"))
    }

    func testHiddenTabAndDeepLinkNeverRequestRestrictedShares() async throws {
        let surface = try await load(page(), restricted: true)
        let model = surface.viewModel
        let header = try XCTUnwrap(model.userProfile.header)
        XCTAssertFalse(surface.visiblePrimaryTabs(header).contains { $0.title == .sharedProfileShares })
        await model.loadMoreUserProfileRows()
        XCTAssertFalse(CannedFeedURLProtocol.capturedURLs.contains { $0.path.hasSuffix("/shares") })
        XCTAssertNil(model.publicShareFeed)
        XCTAssertTrue(model.userProfile.collection.isEmpty)
    }

    func testWithdrawalIsOwnerOnlyAndKeepsCursorAfterLastVisibleItem() async throws {
        let deletion = "/api/v1/shares/" + distribution
        let visitor = try await load(page("users"), viewer: "other")
        XCTAssertThrowsError(try visitor.inspect().find(button: "Delete share"))
        await visitor.viewModel.withdrawProfileShare(distribution)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(deletion), 0)
        let owner = try await load(page("nobody", next: true), viewer: "user-abc")
        let model = owner.viewModel
        XCTAssertNil(model.publicShareFeed)
        _ = try owner.inspect().find(button: "Delete share")
        CannedFeedURLProtocol.requestHandlers["DELETE " + deletion] = (Data(), 503)
        await model.withdrawProfileShare(distribution)
        XCTAssertTrue(model.userProfile.withdrawalFailed)
        XCTAssertFalse(model.userProfile.collection.isEmpty)
        CannedFeedURLProtocol.requestHandlers["DELETE " + deletion] = (Data(), 204)
        await model.withdrawProfileShare(distribution)
        XCTAssertTrue(model.userProfile.collection.isEmpty)
        XCTAssertTrue(model.userProfile.pagination.hasMore)
        XCTAssertFalse(model.userProfile.withdrawalFailed)
        XCTAssertThrowsError(try owner.inspect().find(text: "No results"))
        XCTAssertNoThrow(try owner.inspect().find(button: "Load more"))
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(deletion), 2)
        CannedFeedURLProtocol.handlers[pagePath] = try (page("nobody"), 200)
        await model.loadMoreUserProfileRows()
        XCTAssertTrue(model.userProfile.collection.isEmpty)
    }

    func testAlreadyRemovedShareKeepsTheOtherRowFeedAndCursor() async throws {
        let model = try await load(page(next: true), viewer: "user-abc").viewModel
        CannedFeedURLProtocol.handlers[pagePath] = try (page(next: true, news: true, cursor: "second"), 200)
        await model.loadMoreUserProfileRows()
        CannedFeedURLProtocol.requestHandlers["DELETE /api/v1/shares/" + distribution] = (Data(), 404)
        await model.withdrawProfileShare(distribution)
        XCTAssertFalse(model.userProfile.withdrawalFailed)
        XCTAssertEqual(model.userProfile.collection.paginationItems.map(\.id), [articleDistribution])
        XCTAssertNotNil(model.publicShareFeed)
        XCTAssertTrue(model.userProfile.pagination.hasMore)
        CannedFeedURLProtocol.handlers[pagePath] = try (page(), 200)
        await model.loadMoreUserProfileRows()
        XCTAssertEqual(model.userProfile.collection.paginationItems.map(\.id), [articleDistribution])
        XCTAssertFalse(model.userProfile.pagination.hasMore)
    }

    func testDeniedContinuationClearsPriorSharesAndPublicDiscovery() async throws {
        let model = try await load(page(next: true)).viewModel
        CannedFeedURLProtocol.handlers[pagePath] = (Data(), 503)
        await model.loadMoreUserProfileRows()
        XCTAssertNotNil(model.userProfile.appendError)
        XCTAssertFalse(model.userProfile.collection.isEmpty)
        CannedFeedURLProtocol.handlers[pagePath] = (Data(), 404)
        await model.loadMoreUserProfileRows()
        XCTAssertTrue(model.userProfile.collection.isEmpty)
        XCTAssertNil(model.publicShareFeed)
        XCTAssertFalse(model.userProfile.pagination.hasMore)
    }

    func testWithdrawalInFlightCannotCrossTheOriginalSessionOrRunTwice() async throws {
        let model = try await load(page(), viewer: "user-abc").viewModel
        let deletion = "/api/v1/shares/" + distribution
        CannedFeedURLProtocol.requestHandlers["DELETE " + deletion] = (Data(), 204)
        CannedFeedURLProtocol.suspendResponse(path: deletion)
        defer { CannedFeedURLProtocol.releaseResponse(path: deletion) }
        let barrier = CannedFeedURLProtocol.requestBarrier(path: deletion, method: "DELETE")
        let removal = Task { await model.withdrawProfileShare(distribution) }
        _ = try await barrier.wait()
        await model.withdrawProfileShare(distribution)
        model.client?.fenceSessionRequests()
        CannedFeedURLProtocol.releaseResponse(path: deletion)
        await removal.value
        XCTAssertFalse(model.ownsProfileShares)
        XCTAssertNil(model.publicShareFeed)
        XCTAssertTrue(model.userProfile.withdrawnShares.isEmpty)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(deletion), 1)
    }

    private var unavailablePage: Data {
        Data("""
        {
          "shares_visibility":"everyone",
          "results":[{
            "id":"\(distribution)",
            "shared_at":"2026-05-12T10:00:00Z",
            "note":"My original note",
            "unavailable":true
          }],
          "page_info":{"has_next_page":true,"end_cursor":"opaque+/="}
        }
        """.utf8)
    }

    func testOwnerCanRemoveUnavailableShareWithoutOpeningTheSourceAndContinue() async throws {
        let surface = try await load(unavailablePage, viewer: "user-abc")
        let model = surface.viewModel
        XCTAssertNoThrow(try surface.inspect().find(text: "Item unavailable"))
        XCTAssertNoThrow(try surface.inspect().find(text: "My original note"))
        XCTAssertThrowsError(try surface.inspect().find(viewWithAccessibilityIdentifier: "public-profile-share"))
        XCTAssertNoThrow(try surface.inspect().find(button: "Remove"))
        let deletion = "/api/v1/shares/" + distribution
        CannedFeedURLProtocol.requestHandlers["DELETE " + deletion] = (Data(), 204)
        await model.withdrawProfileShare(distribution)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(deletion), 1)
        XCTAssertThrowsError(try surface.inspect().find(text: "My original note"))
        XCTAssertThrowsError(try surface.inspect().find(text: "No results"))
        XCTAssertNoThrow(try surface.inspect().find(button: "Load more"))
        CannedFeedURLProtocol.handlers[pagePath] = try (page(news: true), 200)
        await model.loadMoreUserProfileRows()
        XCTAssertNoThrow(try surface.inspect().find(button: "Article"))
    }

    func testVisitorsDropUnavailableRowsAndCanContinueFromAnEmptyPage() async throws {
        for viewer in [nil, "other"] {
            let surface = try await load(unavailablePage, viewer: viewer)
            let model = surface.viewModel
            XCTAssertTrue(model.userProfile.collection.isEmpty)
            XCTAssertThrowsError(try surface.inspect().find(text: "My original note"))
            XCTAssertThrowsError(try surface.inspect().find(text: "Item unavailable"))
            XCTAssertThrowsError(try surface.inspect().find(button: "Remove"))
            XCTAssertThrowsError(try surface.inspect().find(text: "No results"))
            XCTAssertNoThrow(try surface.inspect().find(button: "Load more"))
            CannedFeedURLProtocol.handlers[pagePath] = try (page(news: true), 200)
            await model.loadMoreUserProfileRows()
            let request = try XCTUnwrap(CannedFeedURLProtocol.capturedURLs.last { $0.path == pagePath })
            let query = URLComponents(url: request, resolvingAgainstBaseURL: false)?.queryItems
            XCTAssertEqual(query?.first { $0.name == "after" }?.value, "opaque+/=")
            XCTAssertEqual(model.userProfile.collection.paginationItems.map(\.id), [articleDistribution])
            XCTAssertNoThrow(try surface.inspect().find(button: "Article"))
        }
    }
}
