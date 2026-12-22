import Foundation
import SwiftUI
import ViewInspector
@testable import VouchaFeatures
import VouchaLocalization
import XCTest

@MainActor
extension CommunityDetailActionTests {
    private var invitesPath: String {
        "/api/v1/communities/builders/invites"
    }

    func testFirstAndLaterPagesNameEveryKindOfRecipient() async throws {
        registerCommunityAdminFixtures()
        CannedFeedURLProtocol.queuedHandlers[invitesPath] = [
            (recipientsPage(prefix: "first", cursor: "next"), 200, 0),
            (recipientsPage(prefix: "later", cursor: nil), 200, 0)
        ]
        let viewModel = try CommunityDetailViewModel(client: makeClient(), slug: "builders", initialTab: .invites)

        await viewModel.load()
        await viewModel.loadMoreRows()

        let rows = viewModel.summary.rows
        let english = Locale(identifier: "en")
        let titles = rows.map { $0.localizedTitle(locale: english) }
        let expectedTitles = ["first", "later"].flatMap { prefix in
            ["\(prefix)@example.test", "@\(prefix)-river", "Unknown user", "Deleted user", "Deleted user"]
        }
        XCTAssertEqual(titles, expectedTitles)
        XCTAssertEqual(rows.map(\.targetPath), ["first", "later"].flatMap { prefix -> [String?] in
            [nil, "/user/\(prefix)-river", "/user/\(prefix)-unnamed", nil, nil]
        })
        XCTAssertFalse(titles.contains { $0.contains("-unnamed") || $0.contains("-gone") })
    }

    func testRowsShowTheFourStatusesSeparately() async throws {
        registerCommunityAdminFixtures()
        let date = "\"2026-07-01T00:00:00Z\""
        CannedFeedURLProtocol.handlers[invitesPath] = (page(
            invites: [
                invite(id: "pending"),
                invite(id: "accepted", acceptedAt: date),
                invite(id: "declined", declinedAt: date),
                invite(id: "revoked", revokedAt: date)
            ],
            users: "{}",
            cursor: nil
        ), 200)
        let viewModel = try CommunityDetailViewModel(client: makeClient(), slug: "builders", initialTab: .invites)

        await viewModel.load()

        XCTAssertEqual(
            viewModel.summary.rows.map { $0.localizedDetail(locale: Locale(identifier: "en")) },
            ["Pending", "Accepted", "Declined", "Revoked"]
        )
    }

    func testLinkedRecipientRowOpensTheProfile() async throws {
        registerCommunityAdminFixtures()
        CannedFeedURLProtocol.handlers[invitesPath] = (recipientsPage(prefix: "first", cursor: nil), 200)
        let viewModel = try CommunityDetailViewModel(client: makeClient(), slug: "builders", initialTab: .invites)
        await viewModel.load()
        var opened: [String] = []
        let surface = CommunityWorkspaceSurface(viewModel: viewModel, onNavigate: { opened.append($0) })

        try surface.inspect().find(ViewType.Button.self) { button in
            (try? button.find(text: "@first-river")) != nil
        }.tap()

        XCTAssertEqual(opened, ["/user/first-river"])
    }

    private func recipientsPage(prefix: String, cursor: String?) -> Data {
        page(
            invites: [
                invite(id: "\(prefix)-email", email: "\(prefix)@example.test"),
                invite(id: "\(prefix)-named", userId: "\(prefix)-named"),
                invite(id: "\(prefix)-unnamed", userId: "\(prefix)-unnamed"),
                invite(id: "\(prefix)-missing", userId: "\(prefix)-gone"),
                invite(id: "\(prefix)-nobody")
            ],
            users: """
            {"\(prefix)-named":{"id":"\(prefix)-named","username":"\(prefix)-river"},
            "\(prefix)-unnamed":{"id":"\(prefix)-unnamed","username":null}}
            """,
            cursor: cursor
        )
    }

    private func invite(
        id: String,
        userId: String? = nil,
        email: String? = nil,
        acceptedAt: String = "null",
        declinedAt: String = "null",
        revokedAt: String = "null"
    ) -> (String, String) {
        let userId = userId.map { "\"\($0)\"" } ?? "null"
        let email = email.map { "\"\($0)\"" } ?? "null"
        return (id, """
        {"id":"\(id)","community_id":"community-1","invited_user_id":\(userId),"invited_email":\(email),
        "invited_by_id":"user-1","accepted_at":\(acceptedAt),"accepted_by_id":null,
        "declined_at":\(declinedAt),"revoked_at":\(revokedAt),"created_at":"2026-07-01T00:00:00Z"}
        """)
    }

    private func page(invites: [(String, String)], users: String, cursor: String?) -> Data {
        let results = invites.map { "{\"id\":\"\($0.0)\"}" }.joined(separator: ",")
        let entries = invites.map { "\"\($0.0)\":\($0.1)" }.joined(separator: ",")
        let endCursor = cursor.map { "\"\($0)\"" } ?? "null"
        return Data("""
        {"results":[\(results)],"page_info":{"has_next_page":\(cursor != nil),"end_cursor":\(endCursor)},
        "community_invites":{\(entries)},"users":\(users)}
        """.utf8)
    }
}
