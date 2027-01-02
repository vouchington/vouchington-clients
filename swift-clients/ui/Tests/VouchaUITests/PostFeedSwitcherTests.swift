import Foundation
import ViewInspector
import VouchaAPI
import VouchaCore
@testable import VouchaFeatures
import XCTest

@MainActor
final class PostFeedSwitcherTests: XCTestCase {
    override func setUp() {
        super.setUp()
        CannedFeedURLProtocol.reset()
    }

    override func tearDown() {
        CannedFeedURLProtocol.discardPendingResponses()
        super.tearDown()
    }

    private let following = "/api/v1/feeds/posts/any"
    private let people = "/api/v1/feeds/posts/follow_users"
    private let communities = "/api/v1/feeds/posts/follow_communities"
    private let topics = "/api/v1/feeds/posts/follow_topics"

    func testEachOptionRequestsItsOwnFeed() async {
        for scope in PostFeedScope.allCases {
            CannedFeedURLProtocol.reset()
            let model = PostsListViewModel(client: makeClient(), feedType: scope.rawValue)
            await model.reload()
            XCTAssertEqual(
                CannedFeedURLProtocol.capturedURLs.map(\.path),
                ["/api/v1/feeds/posts/\(scope.rawValue)"]
            )
            XCTAssertEqual(query(CannedFeedURLProtocol.capturedURLs.first), [
                "limit": "20", "sort": "hot", "time_range": "1w"
            ])
        }
    }

    func testOptionsAndLinkPathsFollowTheWeb() {
        XCTAssertEqual(PostFeedScope.allCases, [.following, .people, .topics, .communities])
        XCTAssertEqual(PostFeedScope.allCases.map(\.rawValue), [
            "any", "follow_users", "follow_topics", "follow_communities"
        ])
        for (path, scope) in [
            ("/feed", PostFeedScope.following),
            ("/feed/posts", .following),
            ("/feed/posts/friends", .people),
            ("/feed/posts/communities", .communities),
            ("/feed/posts/topics", .topics)
        ] {
            XCTAssertEqual(PostFeedScope(routePath: path), scope, path)
            XCTAssertEqual(
                NativeRouteCatalog.matchingRoute(for: path)?.entry.destinationIdentifier,
                .feedPosts,
                path
            )
        }
    }

    func testEveryLinkOpensThePostFeedWithItsOptionSelected() throws {
        for (path, scope) in [
            ("/feed/posts", PostFeedScope.following),
            ("/feed/posts/friends", .people),
            ("/feed/posts/communities", .communities),
            ("/feed/posts/topics", .topics)
        ] {
            let route = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: path))
            let sut = NativeRouteDestinationView(
                entry: route.entry,
                client: makeClient(),
                routeMatch: route.match,
                currentUserId: "viewer-1"
            )
            let feed = try sut.inspect().find(PostsListView.self).actualView()

            XCTAssertEqual(feed.viewModel.scope, scope, path)
            XCTAssertEqual(feed.currentUserId, "viewer-1")
        }
    }

    func testSwitcherIsNamedShowsTheSelectionAndSwitches() async throws {
        let model = PostsListViewModel(client: makeClient())
        await model.reload()
        let view = PostsListView(viewModel: model)
        let picker = try view.inspect().find(ViewType.Picker.self)
        try picker.select(value: PostFeedScope.following)
        XCTAssertNil(view.filterQueue?.productSignalTask)

        XCTAssertEqual(try picker.accessibilityLabel().string(), "Feed filters")
        XCTAssertEqual(try picker.selectedValue(PostFeedScope.self), .following)
        for title in ["Following", "People", "Topics", "Communities"] {
            XCTAssertNoThrow(try picker.find(text: title), title)
        }

        let barrier = CannedFeedURLProtocol.requestBarrier(path: topics, method: "GET")
        CannedFeedURLProtocol.suspendResponse(path: topics)
        try picker.select(value: PostFeedScope.topics)
        _ = try await barrier.wait(timeout: .seconds(30))
        CannedFeedURLProtocol.releaseResponse(path: topics)

        XCTAssertEqual(model.scope, .topics)
        await view.filterQueue?.productSignalTask?.value
        let batches = CannedFeedURLProtocol.capturedRequests.filter { $0.method == "POST" }
        XCTAssertEqual(batches.count, 1)
        let body = try XCTUnwrap(batches.first?.body)
        let events = try JSONDecoder().decode([String: [[String: String]]].self, from: Data(body.utf8))
        XCTAssertEqual(events["events"], [
            ["type": "filter", "search_kind": "posts", "filter_name": "feed_type", "filter_value": "follow_topics"]
        ])
    }

    func testSiteWidePostsListHasNoSwitcher() throws {
        let model = PostsListViewModel(client: makeClient(), feedType: "all")

        XCTAssertNil(model.scope)
        XCTAssertThrowsError(try PostsListView(viewModel: model).inspect().find(text: "Following"))
    }

    func testShortAndEmptyPagesKeepLoadingWhileMoreRemain() async {
        CannedFeedURLProtocol.queuedHandlers[communities] = [
            (page(ids: [], next: "a"), 200, 0),
            (page(ids: ["p1"], next: "b"), 200, 0),
            (page(ids: [], next: "c"), 200, 0),
            (page(ids: ["p2"], next: nil), 200, 0)
        ]
        let model = PostsListViewModel(client: makeClient(), feedType: "follow_communities")

        await model.reload()
        XCTAssertEqual(model.items.map(\.id), ["p1"])
        await model.loadNextPage()

        XCTAssertEqual(model.items.map(\.id), ["p1", "p2"])
        XCTAssertFalse(model.hasMore)
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.map { query($0)["after"] }, [nil, "a", "b", "c"])
    }

    func testRepeatedEmptyPagesStopAtLoadMoreInsteadOfTheEmptyState() async throws {
        CannedFeedURLProtocol.queuedHandlers[communities] = (1 ... 6).map {
            (page(ids: [], next: "cursor-\($0)"), 200, 0)
        }
        let model = PostsListViewModel(client: makeClient(), feedType: "follow_communities")

        await model.reload()

        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.count, 5)
        XCTAssertTrue(model.needsManualContinuation)
        let sut = try PostsListView(viewModel: model).inspect()
        XCTAssertNoThrow(try sut.find(button: "Load more"))
        XCTAssertThrowsError(try sut.find(text: "Posts from communities you joined appear here"))
    }

    func testARepeatedCursorEndsTheList() async {
        CannedFeedURLProtocol.queuedHandlers[people] = [
            (page(ids: ["p1"], next: "a"), 200, 0),
            (page(ids: ["p2"], next: "b"), 200, 0),
            (page(ids: [], next: "a"), 200, 0)
        ]
        let model = PostsListViewModel(client: makeClient(), feedType: "follow_users")

        await model.reload()
        await model.loadNextPage()
        await model.loadNextPage()
        await model.loadNextPage()

        XCTAssertFalse(model.hasMore)
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.count, 3)
    }

    func testCommunitiesEmptyStateLinksToTheCommunities() async throws {
        CannedFeedURLProtocol.handlers[communities] = (page(ids: [], next: nil), 200)
        let model = PostsListViewModel(client: makeClient(), feedType: "follow_communities")
        await model.reload()
        var opened: [String] = []

        let sut = try PostsListView(viewModel: model, onNavigate: { opened.append($0) }).inspect()

        XCTAssertNoThrow(try sut.find(text: "Community Posts"))
        XCTAssertNoThrow(try sut.find(text: "Posts from communities you joined"))
        XCTAssertNoThrow(try sut.find(text: "Posts from communities you joined appear here"))
        try sut.find(button: "Browse Communities").tap()
        XCTAssertEqual(opened, ["/communities"])
    }

    func testRowsAndCursorOfTheEarlierOptionAreDropped() async {
        CannedFeedURLProtocol.handlers[following] = (page(ids: ["old"], next: "old-cursor"), 200)
        CannedFeedURLProtocol.handlers[people] = (page(ids: ["new"], next: nil), 200)
        let model = PostsListViewModel(client: makeClient())
        await model.reload()

        await model.select(.people)

        XCTAssertEqual(model.items.map(\.id), ["new"])
        XCTAssertNil(query(CannedFeedURLProtocol.capturedURLs.last)["after"])
    }

    func testAnErrorOfTheEarlierOptionIsDropped() async {
        CannedFeedURLProtocol.handlers[following] = (Data("{}".utf8), 500)
        CannedFeedURLProtocol.handlers[topics] = (page(ids: ["new"], next: nil), 200)
        let model = PostsListViewModel(client: makeClient())
        await model.reload()
        XCTAssertNotNil(model.pagination.lastError)

        await model.select(.topics)

        XCTAssertFalse(model.hasPaginationError)
        XCTAssertEqual(model.items.map(\.id), ["new"])
    }

    func testALateResponseForTheEarlierOptionIsIgnored() async {
        CannedFeedURLProtocol.handlers[people] = (page(ids: ["late"], next: "late-cursor"), 200)
        CannedFeedURLProtocol.handlers[topics] = (page(ids: ["current"], next: nil), 200)
        let model = PostsListViewModel(client: makeClient())
        CannedFeedURLProtocol.suspendResponse(path: people)
        let earlier = Task { await model.select(.people) }
        let suspended = await CannedFeedURLProtocol.waitForSuspendedResponse(path: people)
        XCTAssertTrue(suspended)

        await model.select(.topics)
        CannedFeedURLProtocol.releaseResponse(path: people)
        await earlier.value

        XCTAssertEqual(model.items.map(\.id), ["current"])
        XCTAssertFalse(model.hasMore)
    }

    func testAnotherAccountNeverSeesTheEarlierList() async throws {
        CannedFeedURLProtocol.queuedHandlers[following] = [
            (page(ids: ["mine"], next: "mine-cursor"), 200, 0),
            (page(ids: ["theirs"], next: nil), 200, 0)
        ]
        let model = PostsListViewModel(client: makeClient())
        await model.reload(accountId: "a")

        let switched = try PostsListView(viewModel: model, currentUserId: "b").inspect()
        XCTAssertThrowsError(try switched.find(text: "Post mine"))
        XCTAssertThrowsError(try switched.find(button: "Load more"))

        await model.reload(accountId: "b")

        XCTAssertEqual(model.items.map(\.id), ["theirs"])
        XCTAssertNil(query(CannedFeedURLProtocol.capturedURLs.last)["after"])
    }

    func testAFailedHideDoesNotRestoreThePostIntoAnotherOption() async {
        let hide = "/api/v1/bookmarks/post/old/hide"
        CannedFeedURLProtocol.handlers[following] = (page(ids: ["old"], next: nil), 200)
        CannedFeedURLProtocol.handlers[topics] = (page(ids: ["new"], next: nil), 200)
        CannedFeedURLProtocol.handlers[hide] = (Data("{}".utf8), 500)
        let model = PostsListViewModel(client: makeClient())
        await model.reload()
        CannedFeedURLProtocol.suspendResponse(path: hide)
        let pending = Task { await model.toggleHide(postId: "old") }
        let suspended = await CannedFeedURLProtocol.waitForSuspendedResponse(path: hide)
        XCTAssertTrue(suspended)

        await model.select(.topics)
        CannedFeedURLProtocol.releaseResponse(path: hide)
        await pending.value

        XCTAssertEqual(model.items.map(\.id), ["new"])
        XCTAssertFalse(model.isHidden(postId: "old"))
    }

    func testSharedRowsNameTheSharer() async throws {
        CannedFeedURLProtocol.handlers[people] = (
            page(ids: ["p1"], next: nil, sharedBy: "friend", note: "A **literal** note"),
            200
        )
        let model = PostsListViewModel(client: makeClient(), feedType: "follow_users")

        await model.reload()

        let view = PostsListView(viewModel: model)
        XCTAssertNoThrow(try view.inspect().find(text: "Shared by friend"))
        XCTAssertNoThrow(try view.inspect().find(text: "A **literal** note"))
        CannedFeedURLProtocol.handlers[people] = (page(ids: ["p1"], next: nil), 200)
        await model.reload()
        XCTAssertThrowsError(try view.inspect().find(text: "A **literal** note"))
    }

    func testDirectAndSharedDeliveriesStayDistinctAcrossPagesAndHideRollback() async throws {
        CannedFeedURLProtocol.queuedHandlers[people] = [
            (page(ids: ["p1"], next: "c1"), 200, 0),
            (page(ids: ["p1"], next: "c2", sharedBy: "a", note: "First note", delivery: "one"), 200, 0),
            (page(ids: ["p1"], next: "c3", sharedBy: "b", note: "Second note", delivery: "two"), 200, 0),
            (page(ids: ["p1"], next: nil, sharedBy: "b", note: "Updated note", delivery: "two"), 200, 0)
        ]
        let model = PostsListViewModel(client: makeClient(), feedType: "follow_users")
        await model.reload()
        await model.loadNextPage()
        XCTAssertEqual(model.items.count, 2)
        await model.loadNextPage()
        await model.loadNextPage()
        let view = PostsListView(viewModel: model)
        XCTAssertEqual(model.items.count, 3)
        XCTAssertNoThrow(try view.inspect().find(text: "First note"))
        XCTAssertNoThrow(try view.inspect().find(text: "Updated note"))
        XCTAssertThrowsError(try view.inspect().find(text: "Second note"))
        CannedFeedURLProtocol.handlers["/api/v1/bookmarks/post/p1/hide"] = (Data(), 403)
        await model.toggleHide(postId: "p1")
        XCTAssertEqual(model.items.count, 3)
        XCTAssertNoThrow(try view.inspect().find(text: "First note"))
        XCTAssertNoThrow(try view.inspect().find(text: "Updated note"))
    }

    func testHideRollbackUsesLatestPostForAllDeliveries() async throws {
        let hide = "/api/v1/bookmarks/post/p1/hide"
        CannedFeedURLProtocol.queuedHandlers[people] = [
            (page(ids: ["p1"], next: "next", sharedBy: "a", note: "First", delivery: "one"), 200, 0),
            (page(ids: ["p1"], next: nil, sharedBy: "b", note: "Second", delivery: "two", title: "New"), 200, 0)
        ]
        let model = PostsListViewModel(client: makeClient(), feedType: "follow_users")
        await model.reload()
        CannedFeedURLProtocol.handlers[hide] = (Data(), 403)
        CannedFeedURLProtocol.suspendResponse(path: hide)
        defer { CannedFeedURLProtocol.releaseResponse(path: hide) }
        let barrier = CannedFeedURLProtocol.requestBarrier(path: hide, method: "PUT")
        let pending = Task { await model.toggleHide(postId: "p1") }
        _ = try await barrier.wait()
        await model.loadNextPage()
        CannedFeedURLProtocol.releaseResponse(path: hide)
        await pending.value
        XCTAssertEqual(model.items.map(\.title), ["New", "New"])
        XCTAssertEqual(model.pagination.items.map { $0.share?.note }, ["First", "Second"])
    }

    func testAnUnnamedSharerOnALaterPageAddsNoSharerLine() async {
        CannedFeedURLProtocol.queuedHandlers[people] = [
            (page(ids: ["p1"], next: "c1", sharedBy: "friend"), 200, 0),
            (page(ids: ["p2"], next: nil, sharedBy: "ghost", sharerHasUsername: false), 200, 0)
        ]
        let model = PostsListViewModel(client: makeClient(), feedType: "follow_users")

        await model.reload()
        await model.loadNextPage()

        XCTAssertEqual(model.items.map(\.id), ["p1", "p2"])
        XCTAssertEqual(model.pagination.items.map { $0.share?.username }, ["friend", nil])
    }

    /// A page whose posts are copies of the shared feed fixture's post under new ids.
    private func page(
        ids: [String], next: String?, sharedBy: String? = nil, sharerHasUsername: Bool = true,
        note: String? = nil, delivery: String? = nil, title: String? = nil
    ) -> Data {
        do {
            let fixture = try XCTUnwrap(JSONSerialization.jsonObject(
                with: ApiFixtureLoader.data("swift.posts.feed.default")
            ) as? [String: Any])
            let template = try XCTUnwrap((fixture["posts"] as? [String: [String: Any]])?.values.first)
            var posts: [String: Any] = [:]
            for id in ids {
                posts[id] = template.merging(["id": id, "title": title ?? "Post \(id)"]) { _, new in new }
            }
            var page: [String: Any] = [
                "results": ids.map { id in
                    var result = ["entity_id": id]
                    result["shared_by_id"] = sharedBy
                    result["delivery_type"] = sharedBy == nil ? "direct" : "share"
                    result["note"] = note
                    result["id"] = delivery
                    return result
                },
                "posts": posts,
                "posts_metrics": [String: Any](),
                "post_elections": [String: Any](),
                "page_info": ["has_next_page": next != nil, "end_cursor": next.map { $0 as Any } ?? NSNull()]
            ]
            page["users"] = sharedBy.map { id in
                [id: ["id": id as Any, "username": sharerHasUsername ? id as Any : NSNull()]]
            }
            return try JSONSerialization.data(withJSONObject: page)
        } catch {
            XCTFail("Could not build a feed page: \(error)")
            return Data()
        }
    }

    private func query(_ url: URL?) -> [String: String] {
        let items = url.flatMap { URLComponents(url: $0, resolvingAgainstBaseURL: false)?.queryItems } ?? []
        return Dictionary(uniqueKeysWithValues: items.map { ($0.name, $0.value ?? "") })
    }

    private func makeClient() -> APIClient {
        APIClient(
            config: AppConfig(baseURL: URL(string: "http://localhost:2999")!, turnstileSiteKey: "test-site-key"),
            cookieStorage: HTTPCookieStorage(),
            protocolClasses: [CannedFeedURLProtocol.self]
        )
    }
}
