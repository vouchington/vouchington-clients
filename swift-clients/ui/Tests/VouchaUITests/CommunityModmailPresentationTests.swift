import Foundation
import ViewInspector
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
