import Foundation
import SwiftUI
import ViewInspector
import VouchaAPI
@testable import VouchaFeatures
import VouchaLocalization
import XCTest

@MainActor
final class ListFollowTests: NativeRouteSurfaceViewModelTestCase {
    private let me = "/api/v1/my/identity"
    private let followed = "/api/v1/lists/following"
    private let bookmarks = "/api/v1/bookmarks/list/list-1"
    private let list = """
    {"id":"list-1","name":"Public queue","visibility":"public","owner_user_id":"owner",
     "created_at":"2026-01-01T00:00:00Z","updated_at":"2026-01-01T00:00:00Z","removed_at":null}
    """

    private func session() throws -> ListFollowSession {
        CannedFeedURLProtocol.handlers[me] = (PrivateUserTestFixture.identityEnvelope(), 200)
        CannedFeedURLProtocol.handlers["/api/v1/lists/list-1"] = (Data("{\"list\":\(list)}".utf8), 200)
        CannedFeedURLProtocol.handlers[bookmarks] = (Data(#"{"bookmarks":{}}"#.utf8), 200)
        return try ListFollowSession(client: makeClient(), viewerId: "user-1")
    }

    func testSignedInSearchOpensListWithFollowAndRetainsContentOnBookmarkFailure() async throws {
        let viewer = try session()
        let row = NativeRouteDestinationRow(
            id: "list-1", icon: "list.bullet", title: .verbatim("Public"), detail: .verbatim("")
        )
        let route = try NativeRouteSurfaceViewModel(
            entry: entry(for: .webSearch), client: viewer.client, isSignedIn: true, currentUserId: viewer.viewerId
        )
        CannedFeedURLProtocol.handlers["/api/v1/lists/list-1/items"] = (ListsViewModelTests.itemsData, 200)
        let view = PublicSearchListView(client: viewer.client, list: row, viewerId: route.listViewerId)
        try await view.inspect().find(ViewType.ScrollView.self).callTask()
        XCTAssertNoThrow(try view.inspect().find(button: "Follow"))
        CannedFeedURLProtocol.handlers[bookmarks] = (Data(), 500)
        try await view.inspect().find(ViewType.ScrollView.self).callTask()
        XCTAssertNoThrow(try view.inspect().find(text: "Saved article"))
        XCTAssertNoThrow(try view.inspect().find(button: "Try Again"))
        XCTAssertThrowsError(try view.inspect().find(button: "Delete"))
        let anonymous = try NativeRouteSurfaceViewModel(
            entry: entry(for: .webSearch), client: viewer.client, currentUserId: viewer.viewerId
        )
        XCTAssertNil(anonymous.listViewerId)
    }

    func testPublicListReadsCurrentBookmarkAndRechecksIdentityBeforeWrites() async throws {
        let model = try PublicListFollow(session: session(), id: "list-1")
        let button = PublicListFollowButton(model: model)
        await model.load()
        XCTAssertNoThrow(try button.inspect().find(button: "Follow"))
        CannedFeedURLProtocol.handlers[bookmarks + "/follow"] = (Data("{}".utf8), 200)
        await model.toggle()
        XCTAssertNoThrow(try button.inspect().find(button: "Unfollow"))
        CannedFeedURLProtocol.handlers[bookmarks + "/follow"] = (Data(), 204)
        await model.toggle()
        XCTAssertEqual(model.following, false)
        XCTAssertEqual(CannedFeedURLProtocol.capturedRequests.map(\.method), [
            "GET", "GET", "GET", "GET", "PUT", "GET", "DELETE"
        ])
        CannedFeedURLProtocol.handlers[bookmarks] = (Data(#"{"bookmarks":{"follow":true}}"#.utf8), 200)
        await model.load()
        XCTAssertEqual(model.following, true)
        CannedFeedURLProtocol.handlers[me] = (PrivateUserTestFixture.identityEnvelope(id: "other"), 200)
        await model.toggle()
        XCTAssertNil(model.following)
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.last?.path, me)
        XCTAssertTrue(model.failed)
    }

    func testFollowLimitKeepsTheButtonAndExplainsTheRefusal() async throws {
        let model = try PublicListFollow(session: session(), id: "list-1")
        await model.load()
        CannedFeedURLProtocol.handlers[bookmarks + "/follow"] = (Data(#"{"code":"RELATION_LIMIT_REACHED"}"#.utf8), 409)
        await model.toggle()
        let locale = Locale(identifier: "fr")
        let button = PublicListFollowButton(model: model).environment(\.locale, locale)
        XCTAssertEqual(model.following, false)
        XCTAssertNoThrow(try button.inspect().find(text: UiMessages.string(.sharedRelationLimitFollow, locale: locale)))
        CannedFeedURLProtocol.handlers[bookmarks + "/follow"] = (Data(), 503)
        await model.toggle()
        XCTAssertEqual(model.following, false)
        XCTAssertNoThrow(try button.inspect().find(text: UiMessages.string(
            .nativeSwiftCommunityStatusActionFailed, locale: locale
        )))
    }

    func testLostWriteResponseOffersStatusReloadWithoutAnotherWrite() async throws {
        var confirmed: [Bool] = []
        let model = try PublicListFollow(session: session(), id: "list-1") { confirmed.append($0) }
        await model.load()
        let write = bookmarks + "/follow"
        CannedFeedURLProtocol.errors[write] = URLError(.networkConnectionLost)
        await model.toggle()
        let button = PublicListFollowButton(model: model)
        XCTAssertNoThrow(try button.inspect().find(button: "Try Again"))
        XCTAssertTrue(confirmed.isEmpty)
        CannedFeedURLProtocol.handlers[bookmarks] = (Data(#"{"bookmarks":{"follow":true}}"#.utf8), 200)
        await model.load()
        XCTAssertEqual(confirmed, [true])
        XCTAssertEqual(model.following, true)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(write), 1)
    }

    func testSlowUnfollowDoesNotBlockAnotherRowOrRestoreItsRemoval() async throws {
        let model = try FollowedLists(session: session())
        CannedFeedURLProtocol.handlers[followed] = (page(visible: true, hidden: ["gone"]), 200)
        await model.reload()
        let path = bookmarks + "/follow"
        CannedFeedURLProtocol.handlers[path] = (Data(), 500)
        CannedFeedURLProtocol.handlers["/api/v1/bookmarks/list/gone/follow"] = (Data(), 204)
        CannedFeedURLProtocol.suspendResponse(path: path)
        defer { CannedFeedURLProtocol.releaseResponse(path: path) }
        let barrier = CannedFeedURLProtocol.requestBarrier(path: path, method: "DELETE")
        async let first: Void = model.unfollow("list-1")
        _ = try await barrier.wait()
        await model.unfollow("list-1")
        await model.unfollow("gone")
        XCTAssertEqual(model.pages.items.map(\.id), ["list-1"])
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 1)
        CannedFeedURLProtocol.releaseResponse(path: path)
        await first
        XCTAssertEqual(model.removalFailures, ["list-1"])
        XCTAssertEqual(model.pages.items.map(\.id), ["list-1"])
    }

    func testConcurrentUnfollowsKeepIndependentPendingAndFailureState() async throws {
        for failureFirst in [true, false] {
            let model = try FollowedLists(session: session())
            CannedFeedURLProtocol.handlers[followed] = (page(visible: true, hidden: ["gone"]), 200)
            await model.reload()
            let failed = bookmarks + "/follow"
            let removed = "/api/v1/bookmarks/list/gone/follow"
            CannedFeedURLProtocol.handlers[failed] = (Data(), 500)
            CannedFeedURLProtocol.handlers[removed] = (Data(), 204)
            CannedFeedURLProtocol.suspendResponse(path: failed)
            CannedFeedURLProtocol.suspendResponse(path: removed)
            let failure = CannedFeedURLProtocol.requestBarrier(path: failed, method: "DELETE")
            let success = CannedFeedURLProtocol.requestBarrier(path: removed, method: "DELETE")
            let first = Task { await model.unfollow("list-1") }
            let second = Task { await model.unfollow("gone") }
            defer {
                CannedFeedURLProtocol.releaseResponse(path: failed)
                CannedFeedURLProtocol.releaseResponse(path: removed)
            }
            _ = try await failure.wait()
            _ = try await success.wait()
            XCTAssertEqual(model.removing, ["list-1", "gone"])

            CannedFeedURLProtocol.releaseResponse(path: failureFirst ? failed : removed)
            await (failureFirst ? first : second).value
            XCTAssertEqual(model.removing, failureFirst ? ["gone"] : ["list-1"])
            XCTAssertEqual(model.removalFailures, failureFirst ? ["list-1"] : [])
            XCTAssertEqual(model.pages.items.map(\.id), failureFirst ? ["gone", "list-1"] : ["list-1"])

            CannedFeedURLProtocol.releaseResponse(path: failureFirst ? removed : failed)
            await (failureFirst ? second : first).value
            XCTAssertTrue(model.removing.isEmpty)
            XCTAssertEqual(model.removalFailures, ["list-1"])
            XCTAssertEqual(model.pages.items.map(\.id), ["list-1"])
        }
    }

    func testOwnerNonPublicAndSuspendedViewerCannotFollow() async throws {
        let model = try PublicListFollow(session: session(), id: "list-1")
        for value in [
            list.replacingOccurrences(of: "\"owner\"", with: "\"user-1\""),
            list.replacingOccurrences(of: "\"public\"", with: "\"unlisted\""),
            list.replacingOccurrences(of: "\"list-1\"", with: "\"other\"")
        ] {
            CannedFeedURLProtocol.handlers["/api/v1/lists/list-1"] = (Data("{\"list\":\(value)}".utf8), 200)
            await model.load()
            XCTAssertNil(model.following)
        }
        CannedFeedURLProtocol.handlers[me] = (PrivateUserTestFixture.identityEnvelope(
            overrides: ["suspended_at": "2026-01-01T00:00:00Z"]
        ), 200)
        await model.load()
        await model.toggle()
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.last?.path, me)
        XCTAssertFalse(CannedFeedURLProtocol.capturedURLs.contains { $0.path == bookmarks })
    }

    func testFollowedListSheetOffersUnfollowForItsViewer() async throws {
        let model = try FollowedLists(session: session())
        CannedFeedURLProtocol.handlers[followed] = (page(visible: true, hidden: []), 200)
        await model.reload()
        let list = try XCTUnwrap(model.pages.items.first?.list)
        CannedFeedURLProtocol.handlers["/api/v1/lists/list-1/items"] = (ListsViewModelTests.itemsData, 200)
        CannedFeedURLProtocol.handlers[bookmarks] = (Data(#"{"bookmarks":{"follow":true}}"#.utf8), 200)
        let detail = FollowedListsSection(model: model).detail(for: list)
        try await detail.inspect().find(ViewType.ScrollView.self).callTask()
        XCTAssertNoThrow(try detail.inspect().find(button: "Unfollow"))
        let follow = try detail.inspect().find(PublicListFollowButton.self).actualView().model
        CannedFeedURLProtocol.handlers[bookmarks + "/follow"] = (Data(), 204)
        await follow.toggle()
        XCTAssertTrue(model.pages.items.isEmpty)
        CannedFeedURLProtocol.handlers[bookmarks + "/follow"] = (Data("{}".utf8), 200)
        await follow.toggle()
        XCTAssertEqual(model.pages.items.map(\.id), [list.id])
    }

    func testUnavailableRowsAndPublicListsStaySeparateFromOwnedSelection() async throws {
        let viewer = try session()
        let parent = ListsViewModel(client: viewer.client, publicListId: nil, viewerId: viewer.viewerId)
        let model = try XCTUnwrap(parent.followed)
        CannedFeedURLProtocol.queuedHandlers[followed] = [
            (page(after: "opaque/&", hidden: ["gone"]), 200, 0),
            (page(visible: true, hidden: ["gone", "gone2"]), 200, 0)
        ]
        await model.reload()
        await model.loadMore()
        XCTAssertEqual(model.pages.items.map(\.id), ["gone", "gone2", "list-1"])
        let url = try XCTUnwrap(CannedFeedURLProtocol.capturedURLs.last)
        let query = URLComponents(url: url, resolvingAgainstBaseURL: false)?.queryItems
        XCTAssertEqual(query?.map(\.value), ["25", "opaque/&"])
        let view = ListsView(viewModel: parent)
        XCTAssertNoThrow(try view.inspect().find(text: "Lists you follow"))
        XCTAssertNoThrow(try view.inspect().find(text: "Your lists"))
        XCTAssertNoThrow(try view.inspect().find(text: "Public queue"))
        XCTAssertNoThrow(try view.inspect().find(button: "Unfollow unavailable list 2"))
        XCTAssertNil(parent.selectedList)
        XCTAssertTrue(parent.lists.isEmpty)
        let endpoint = "/api/v1/bookmarks/list/gone2/follow"
        CannedFeedURLProtocol.handlers[endpoint] = (Data(), 204)
        await model.unfollow("gone2")
        XCTAssertEqual(CannedFeedURLProtocol.capturedRequests.last?.method, "DELETE")
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.last?.path, endpoint)
        XCTAssertEqual(model.pages.items.map(\.id), ["gone", "list-1"])
        CannedFeedURLProtocol.handlers[bookmarks + "/follow"] = (Data(), 500)
        await model.unfollow("list-1")
        XCTAssertEqual(model.removalFailures, ["list-1"])
        XCTAssertEqual(model.pages.items.last?.list?.name, "Public queue")
    }

    func testEmptyPageLimitKeepsManualContinuationAndRetry() async throws {
        let model = try FollowedLists(session: session())
        let empty = (1 ... CursorPaginationLimits.maxConsecutiveEmptyPages).map { (page(after: String($0)), 200, 0.0) }
        CannedFeedURLProtocol.queuedHandlers[followed] = empty + [(Data(), 500, 0), (page(hidden: ["late"]), 200, 0)]
        await model.reload()
        XCTAssertTrue(model.pages.needsManualContinuation)
        let section = FollowedListsSection(model: model)
        XCTAssertNoThrow(try section.inspect().find(text: "Load more"))
        await model.loadMore()
        XCTAssertNotNil(model.pages.lastError)
        await model.loadMore()
        XCTAssertEqual(model.pages.items.map(\.id), ["late"])
        XCTAssertFalse(model.pages.hasMore)
    }

    func testAccountFenceWhilePageIsInFlightDiscardsAllFollowedRows() async throws {
        let model = try FollowedLists(session: session())
        CannedFeedURLProtocol.handlers[followed] = (page(visible: true, hidden: ["gone"]), 200)
        CannedFeedURLProtocol.suspendResponse(path: followed)
        let task = Task { await model.reload() }
        let pending = await CannedFeedURLProtocol.waitForSuspendedResponse(path: followed)
        XCTAssertTrue(pending)
        model.session.client.fenceSessionRequests(forSignOut: true)
        CannedFeedURLProtocol.releaseResponse(path: followed)
        await task.value
        XCTAssertTrue(model.pages.items.isEmpty)
    }

    private func page(after: String? = nil, visible: Bool = false, hidden: [String] = []) -> Data {
        let rows = visible ? #"[{"id":"list-1","__entity_type":"list"}]"# : "[]"
        let entries = visible ? "{\"list-1\":\(list)}" : "{}"
        let cursor = after.map { "\"\($0)\"" } ?? "null"
        return Data("""
        {"results":\(rows),"lists":\(entries),"unavailable_list_ids":\(hidden),
         "page_info":{"end_cursor":\(cursor),"has_next_page":\(after != nil)}}
        """.utf8)
    }
}
