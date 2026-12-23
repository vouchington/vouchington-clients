import Foundation
@testable import VouchaFeatures
import VouchaModels
import XCTest

/// Community lists name a named account, one without any name, and one missing from `users`.
/// A member roster calls the last two unknown; bans and the modlog call them deleted.
@MainActor
final class AccountNameScreensTests: NativeRouteSurfaceViewModelTestCase {
    private let base = "/api/v1/communities/builders"
    private let accounts = ["user-named", "user-unnamed", "user-deleted"]

    func testMembersAreNamedOnTheFirstAndLaterPages() async throws {
        let path = "\(base)/members"
        CannedFeedURLProtocol.queuedHandlers[path] = try [
            (page("web.communities.members.default", "community_members", more: true, [accounts[0]]), 200, 0),
            (page("web.communities.members.default", "community_members", more: false, accounts), 200, 0)
        ]
        let model = try CommunityDetailViewModel(client: makeClient(), slug: "builders", initialTab: .members)

        let first = try await model.loadRows(client: makeClient(), after: nil, tab: .members, revision: 0)
        let later = try await model.loadRows(client: makeClient(), after: "later", tab: .members, revision: 0)

        XCTAssertEqual(first.items.map(\.row.title), ["testuser"])
        XCTAssertEqual(later.items.map(\.row.title), ["testuser", "Unknown user", "Unknown user"])
    }

    func testBansAreNamedOnTheFirstAndLaterPages() async throws {
        let fixture = "native.communities.bans.active.default"
        CannedFeedURLProtocol.queuedHandlers["\(base)/bans"] = try [
            (page(fixture, "community_bans", more: true, [accounts[0]]), 200, 0),
            (page(fixture, "community_bans", more: false, accounts), 200, 0)
        ]
        let model = try CommunityDetailViewModel(client: makeClient(), slug: "builders", initialTab: .bans)

        let first = try await model.loadBansRows(client: makeClient(), after: nil)
        let later = try await model.loadBansRows(client: makeClient(), after: "later")

        XCTAssertEqual(first.items.map(\.row.title), ["testuser"])
        XCTAssertEqual(later.items.map(\.row.title), ["testuser", "Deleted user", "Deleted user"])
    }

    func testModlogNamesActorsAndTargets() async throws {
        CannedFeedURLProtocol.handlers["\(base)/modlog"] = try (
            page(
                "web.communities.modlog.default",
                "moderator_actions",
                more: false,
                accounts,
                fields: ["actor_user_id", "target_user_id"]
            ),
            200
        )
        let model = try CommunityDetailViewModel(client: makeClient(), slug: "builders", initialTab: .modlog)

        let rows = try await model.loadModlogRows(client: makeClient(), after: nil).items.map(\.row.detail)

        XCTAssertEqual(rows, [
            "testuser · testuser · Looks good.",
            "Deleted user · Deleted user · Looks good.",
            "Deleted user · Deleted user · Looks good."
        ])
    }

    /// Repeats the fixture's one entry for each account and keeps only the sideloads a server would send.
    private func page(
        _ fixture: String,
        _ collection: String,
        more: Bool,
        _ accounts: [String],
        fields: [String] = ["user_id"]
    ) throws -> Data {
        var root = try XCTUnwrap(
            JSONSerialization.jsonObject(with: ApiFixtureLoader.data(fixture)) as? [String: Any]
        )
        let template = try XCTUnwrap((root[collection] as? [String: [String: Any]])?.values.first)
        let user = try XCTUnwrap((root["users"] as? [String: [String: Any]])?.values.first)
        var entries: [String: Any] = [:]
        var users: [String: Any] = [:]
        for account in accounts {
            var entry = template
            entry["id"] = "entry-\(account)"
            fields.forEach { entry[$0] = account }
            entries["entry-\(account)"] = entry
            guard account != "user-deleted" else { continue }
            var sideload = user
            sideload["id"] = account
            sideload["username"] = account == "user-named" ? "testuser" as Any : NSNull()
            sideload["name"] = NSNull()
            users[account] = sideload
        }
        root[collection] = entries
        root["results"] = accounts.map { ["id": "entry-\($0)"] }
        root["users"] = users
        root["page_info"] = ["has_next_page": more, "end_cursor": more ? "later" as Any : NSNull()]
        return try JSONSerialization.data(withJSONObject: root)
    }
}
