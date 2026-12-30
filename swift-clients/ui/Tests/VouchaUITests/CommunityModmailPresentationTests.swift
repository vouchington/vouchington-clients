import Foundation
import Observation
import ViewInspector
import VouchaAPI
@testable import VouchaFeatures
import VouchaLocalization
import VouchaModels
import VouchaTestSupport
import XCTest

@MainActor
final class CommunityModmailPresentationTests: NativeRouteSurfaceViewModelTestCase {
    private let listPath = "/api/v1/communities/builders/modmail"

    func testFirstAndLaterPagesNameEveryCaseTheSameWay() async throws {
        let names = try fixture("web.communities.modmail.names")
        let firstPage = try makeInbox()
        CannedFeedURLProtocol.handlers[listPath] = (names, 200)
        firstPage.summary.rows = try await firstPage.loadModmailRows(client: makeClient())

        let laterPage = try makeInbox()
        laterPage.modmailThreadPagination.restoreContinuation(endCursor: "later", hasMore: true)
        await laterPage.loadMoreModmail()

        XCTAssertEqual(firstPage.summary.rows, laterPage.summary.rows)
        XCTAssertEqual(firstPage.summary.rows.map(\.title), [
            "User: testuser",
            "Member",
            "User: Deleted user",
            "User: testuser",
            "User: testuser",
            "Anonymous request"
        ])
        let entries = firstPage.summary.rows.compactMap { firstPage.modmailInboxEntry(rowId: $0.id) }
        XCTAssertEqual(entries.map(\.subject.profilePath), [
            "/user/testuser", "/user/user-without-username", nil, "/user/testuser", "/user/testuser", nil
        ])
        XCTAssertEqual(entries.map { english($0.assignee?.text) }, [
            "· Assigned to moderator", nil, nil, "· Assigned to Member", "· Assigned to Deleted user", nil
        ])
        XCTAssertEqual(entries.map { $0.assignee?.profilePath }, [
            "/user/moderator", nil, nil, "/user/user-moderator-without-username", nil, nil
        ])
        XCTAssertEqual(entries.map(\.threadPath), firstPage.summary.rows.map {
            "/communities/builders/modmail/\($0.id)"
        })
    }

    func testHeaderShowsTheMemberToModeratorsAndTheCommunityToTheMember() throws {
        let thread = try makeDecoder().decode(
            CommunityModmailThreadResponse.self,
            from: fixture("web.communities.modmail-thread.default")
        ).thread

        let moderator = CommunityModmailPresentation.header(thread, isModerator: true)
        let member = CommunityModmailPresentation.header(thread, isModerator: false)

        XCTAssertEqual(moderator.rows.map(\.title), ["Member: testuser", "Assigned to: moderator"])
        XCTAssertEqual(moderator.rows.map(\.targetPath), ["/user/testuser", "/user/moderator"])
        XCTAssertEqual(member.rows.map(\.title), ["Test Community", "Assigned to: moderator"])
        XCTAssertEqual(member.rows.map(\.targetPath), [nil, "/user/moderator"])
    }

    func testMessagesRouteAddsTheHeaderAndKeepsMessagesWhenItFails() async throws {
        let path = "/api/v1/communities/example/modmail/thread-1"
        CannedFeedURLProtocol.handlers["\(path)/messages"] = (Self.messages, 200)
        CannedFeedURLProtocol.queuedHandlers[path] = try [
            (fixture("web.communities.modmail-thread.default"), 200, 0),
            (Data("{}".utf8), 500, 0)
        ]
        let loaded = try makeMessagesRoute()
        await loaded.load()
        XCTAssertEqual(
            loaded.rows.dropFirst().map(\.title),
            ["Test Community", "Assigned to: moderator", "testuser"]
        )

        let headerFailed = try makeMessagesRoute()
        await headerFailed.load()
        XCTAssertEqual(headerFailed.rows.dropFirst().map(\.title), ["testuser"])
    }

    func testCommunityThreadRouteHeaderFollowsTheViewerRoleAndItsFailureKeepsMessages() async throws {
        let path = "/api/v1/communities/builders/modmail/thread-1"
        CannedFeedURLProtocol.handlers["\(path)/messages"] = (Self.messages, 200)
        let thread = try fixture("web.communities.modmail-thread.default")

        CannedFeedURLProtocol.handlers[path] = (thread, 200)
        let moderator = try makeThread(isSiteModerator: true)
        _ = try await moderator.loadModmailRows(client: makeClient())
        let member = try makeThread(isSiteModerator: false)
        _ = try await member.loadModmailRows(client: makeClient())
        CannedFeedURLProtocol.handlers[path] = (Data("{}".utf8), 500)
        let failed = try makeThread(isSiteModerator: true)
        let failedRows = try await failed.loadModmailRows(client: makeClient())

        XCTAssertEqual(moderator.modmailThreadHeader?.rows.first?.title, "Member: testuser")
        XCTAssertEqual(member.modmailThreadHeader?.rows.first?.title, "Test Community")
        XCTAssertNil(failed.modmailThreadHeader)
        XCTAssertEqual(failedRows.map(\.detail), ["Hello"])
    }

    func testThreadCardOpensTheProfileAndTheThreadSeparately() throws {
        let threads = try makeDecoder().decode(
            CommunityModmailThreadsResponse.self,
            from: fixture("web.communities.modmail.names")
        ).results
        let thread = try XCTUnwrap(threads.first)
        var paths: [String] = []
        let card = CommunityModmailThreadCard(
            entry: CommunityModmailPresentation.inboxEntry(thread, slug: "builders")
        ) { paths.append($0) }

        try card.inspect().find(button: "User: testuser").tap()
        try card.inspect().find(button: "Thread \(thread.id)").tap()

        XCTAssertEqual(paths, ["/user/testuser", "/communities/builders/modmail/\(thread.id)"])
    }

    func testLateReloadKeepsPrimaryMessagesAndAppliesCommunityDetail() async throws {
        try await checkLateReload(fails: false)
    }

    func testDelayedHeaderIsDiscardedWhenTheSessionChanges() async throws {
        try await checkDelayedHeader { client, _ in client.fenceSessionRequests() }
    }

    func testDelayedHeaderIsDiscardedWhenLeavingModmail() async throws {
        try await checkDelayedHeader { _, model in model.selectedTab = .posts }
    }

    private func checkDelayedHeader(_ leave: (APIClient, CommunityDetailViewModel) -> Void) async throws {
        let client = try makeClient()
        let model = CommunityDetailViewModel(
            client: client, slug: "builders", initialTab: .modmail, modmailThreadId: "thread-1"
        )
        let path = "/api/v1/communities/builders/modmail/thread-1"
        CannedFeedURLProtocol.handlers["\(path)/messages"] = (Self.messages, 200)
        CannedFeedURLProtocol.handlers[path] = try (fixture("web.communities.modmail-thread.default"), 200)
        CannedFeedURLProtocol.suspendResponse(path: path)
        defer { CannedFeedURLProtocol.releaseResponse(path: path) }
        let load = Task { try await model.loadModmailRows(client: client) }
        guard await CannedFeedURLProtocol.waitForSuspendedResponse(path: path) else { return XCTFail("Missing header") }
        leave(client, model)
        CannedFeedURLProtocol.releaseResponse(path: path)
        let rows = try await load.value
        XCTAssertTrue(rows.isEmpty)
        XCTAssertNil(model.modmailThreadHeader)
    }

    func testFailedLateReloadStillFetchesHeaderAfterPrimaryRecovery() async throws {
        try await checkLateReload(fails: true)
    }

    private func checkLateReload(fails: Bool) async throws {
        registerCommunityAdminFixtures()
        CannedFeedURLProtocol.handlers["/api/v1/communities/builders/modmail/thread-1"] = try (
            fixture("web.communities.modmail-thread.default"), 200
        )
        let model = try CommunityDetailViewModel(
            client: makeClient(), slug: "builders", initialTab: .modmail, modmailThreadId: "thread-1"
        )
        let path = "/api/v1/communities/builders/modmail/thread-1/messages"
        let original = try XCTUnwrap(CannedFeedURLProtocol.handlers[path])
        CannedFeedURLProtocol.suspendResponse(path: path)
        defer { CannedFeedURLProtocol.releaseResponse(path: path) }
        let sending = Task { await model.sendModmailMessage(conversationId: "thread-1", text: "Please review") }
        guard await CannedFeedURLProtocol.waitForSuspendedResponse(path: path) else { return XCTFail("Missing send") }
        CannedFeedURLProtocol.handlers[path] = fails ? (Data("{}".utf8), 503) : (
            Data(#"{"results":[],"page_info":{"has_next_page":false,"end_cursor":null}}"#.utf8), 200
        )
        let reload = Task { await model.load() }
        guard await CannedFeedURLProtocol.waitForSuspendedResponse(path: path, minimumCount: 2) else {
            return XCTFail("Missing ordinary read")
        }
        CannedFeedURLProtocol.handlers[path] = original
        CannedFeedURLProtocol.releaseOldestResponse(path: path)
        guard await CannedFeedURLProtocol.waitForSuspendedResponse(path: path, minimumCount: 2) else {
            return XCTFail("Missing primary read")
        }
        CannedFeedURLProtocol.releaseNewestResponse(path: path)
        let confirmed = await sending.value
        XCTAssertTrue(confirmed)
        XCTAssertEqual(model.modmailRowIds, ["message-1"])
        CannedFeedURLProtocol.releaseResponse(path: path)
        await reload.value
        XCTAssertNotNil(model.modmailThreadHeader)
        XCTAssertEqual(model.summary.title, "Builders")
        XCTAssertEqual(model.summary.rows.map(\.detail), ["Please review"])
        XCTAssertEqual(model.modmailRowIds, ["message-1"])
    }

    func testConfirmedReplyRetriesOnlyLatestMessagesFromTheControls() async throws {
        let model = try makeThread(isSiteModerator: false)
        let path = "\(listPath)/thread-1/messages"
        CannedFeedURLProtocol.handlers[path] = (Self.messages, 200)
        model.summary.rows = try await model.loadModmailRows(client: makeClient())
        CannedFeedURLProtocol.requestHandlers["POST \(path)"] = (Data("{}".utf8), 200)
        CannedFeedURLProtocol.handlers[path] = (Data("{}".utf8), 503)
        let sent = await model.sendModmailMessage(conversationId: "thread-1", text: "Hello")
        XCTAssertTrue(sent)
        XCTAssertEqual(model.summary.rows.count, 1)
        let controls = CommunityModmailControls(viewModel: model, isSignedIn: true, canModerate: false, showSignIn: {})
        XCTAssertNoThrow(try controls.inspect().find(text: "Could not load the latest messages."))

        let latest = String(decoding: Self.messages, as: UTF8.self)
            .replacingOccurrences(of: "message-1", with: "message-2")
            .replacingOccurrences(of: #""has_next_page":false"#, with: #""has_next_page":true"#)
            .replacingOccurrences(of: #""end_cursor":null"#, with: #""end_cursor":"older""#)
        CannedFeedURLProtocol.handlers[path] = (Data(latest.utf8), 200)
        let applied = expectation(description: "Message page applied")
        withObservationTracking { _ = model.summary.rows } onChange: { applied.fulfill() }
        try controls.inspect().find(button: "Try Again").tap()
        let timeout: TimeInterval = 5
        await fulfillment(of: [applied], timeout: timeout)
        XCTAssertNil(model.pendingModmailRefresh)
        XCTAssertEqual(model.modmailRowIds, ["message-2"])
        await model.loadMoreModmail()
        let requests = CannedFeedURLProtocol.capturedRequests.filter { $0.url.path == path }
        XCTAssertEqual(requests.map(\.method), ["GET", "POST", "GET", "GET", "GET"])
        XCTAssertEqual(requests.map { $0.url.query?.contains("consistency=primary") == true }, [
            false, false, true, true, false
        ])
        XCTAssertTrue(try XCTUnwrap(requests.last?.url.query).contains("after=older"))
    }

    func testConflictChecksResolutionBeforeReadingLatestMessages() async throws {
        let model = try makeThread(isSiteModerator: false)
        let path = "\(listPath)/thread-1"
        let thread = try String(decoding: fixture("web.communities.modmail-thread.default"), as: UTF8.self)
        CannedFeedURLProtocol.handlers[path] = (Data(thread.utf8), 200)
        CannedFeedURLProtocol.requestHandlers["POST \(path)/messages"] = (Data("{}".utf8), 409)
        CannedFeedURLProtocol.handlers["\(path)/messages"] = (Self.messages, 200)

        let first = await model.sendModmailMessage(conversationId: "thread-1", text: "Hello")
        XCTAssertFalse(first)
        XCTAssertNil(model.resolvedModmailId)
        XCTAssertTrue(model.summary.rows.isEmpty)
        let resolved = thread.replacingOccurrences(
            of: #""resolved_at": null"#, with: #""resolved_at": "2026-01-01T00:00:00Z""#
        )
        CannedFeedURLProtocol.handlers[path] = (Data(resolved.utf8), 200)
        let second = await model.sendModmailMessage(conversationId: "thread-1", text: "Hello")
        XCTAssertFalse(second)
        XCTAssertEqual(model.resolvedModmailId, "thread-1")
        XCTAssertEqual(model.summary.rows.count, 1)
        let reads = CannedFeedURLProtocol.capturedRequests.filter {
            $0.method == "GET" && $0.url.path == "\(path)/messages"
        }
        XCTAssertEqual(reads.count, 1)
        XCTAssertTrue(try XCTUnwrap(reads.first?.url.query).contains("consistency=primary"))
    }

    private func makeMessagesRoute() throws -> NativeRouteSurfaceViewModel {
        let route = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/messages/modmail/example/thread-1"))
        return try NativeRouteSurfaceViewModel(
            entry: route.entry,
            client: makeClient(),
            routeMatch: route.match,
            isSignedIn: true,
            currentUserId: "user-1"
        )
    }

    private func makeInbox() throws -> CommunityDetailViewModel {
        try CommunityDetailViewModel(client: makeClient(), slug: "builders", initialTab: .modmail)
    }

    private func makeThread(isSiteModerator: Bool) throws -> CommunityDetailViewModel {
        try CommunityDetailViewModel(
            client: makeClient(),
            slug: "builders",
            initialTab: .modmail,
            isSiteModerator: isSiteModerator,
            modmailThreadId: "thread-1"
        )
    }

    private func makeDecoder() -> JSONDecoder {
        let decoder = JSONDecoder()
        decoder.keyDecodingStrategy = .convertFromSnakeCase
        decoder.dateDecodingStrategy = .iso8601
        return decoder
    }

    private func fixture(_ id: String) throws -> Data {
        try Data(contentsOf: ContractRoot.fixtureURL("responses/\(id).json", root: ContractRoot.url()))
    }

    private func english(_ text: UiVerbatimText?) -> String? {
        text.map { UiMessages.string($0, locale: .english) }
    }

    private static let messages = Data(
        #"{"results":[{"id":"message-1","conversation_id":"thread-1","body_text":"Hello","created_by_id":"user-1","sender_username":"testuser","created_at":"2026-01-01T00:00:00Z","updated_at":"2026-01-01T00:00:00Z","deleted_at":null}],"page_info":{"has_next_page":false,"start_cursor":null,"end_cursor":null}}"#
            .utf8
    )
}
