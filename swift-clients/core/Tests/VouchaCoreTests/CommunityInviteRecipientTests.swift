import Foundation
import VouchaModels
import XCTest

final class CommunityInviteRecipientTests: XCTestCase {
    func testRecipientsAreNamedFromTheUsersSideload() throws {
        let response = try decode(invites: [
            invite(id: "email", userId: nil, email: "friend@example.com"),
            invite(id: "named", userId: "user-2", email: nil),
            invite(id: "unnamed", userId: "user-3", email: nil),
            invite(id: "missing", userId: "user-4", email: nil),
            invite(id: "nobody", userId: nil, email: nil)
        ], users: #"{"user-2":{"id":"user-2","username":"river"},"user-3":{"id":"user-3","username":null}}"#)

        let recipients = response.communityInvites.mapValues { $0.recipient(users: response.users) }

        XCTAssertEqual(recipients["email"], .email("friend@example.com"))
        XCTAssertEqual(recipients["named"], .person(.username("river", profilePath: "/user/river")))
        XCTAssertEqual(recipients["unnamed"], .person(.member(profilePath: "/user/user-3")))
        XCTAssertEqual(recipients["missing"], .person(.deleted))
        XCTAssertEqual(recipients["nobody"], .person(.deleted))
    }

    func testStatusSeparatesPendingAcceptedDeclinedAndRevoked() throws {
        let date = "\"2026-07-01T00:00:00Z\""
        let response = try decode(invites: [
            invite(id: "pending"),
            invite(id: "accepted", acceptedAt: date),
            invite(id: "declined", declinedAt: date),
            invite(id: "revoked", revokedAt: date),
            invite(id: "revoked-after-answer", acceptedAt: date, declinedAt: date, revokedAt: date),
            invite(id: "accepted-after-decline", acceptedAt: date, declinedAt: date)
        ], users: "{}")

        let statuses = response.communityInvites.mapValues(\.status)

        XCTAssertEqual(statuses["pending"], .pending)
        XCTAssertEqual(statuses["accepted"], .accepted)
        XCTAssertEqual(statuses["declined"], .declined)
        XCTAssertEqual(statuses["revoked"], .revoked)
        XCTAssertEqual(statuses["revoked-after-answer"], .revoked)
        XCTAssertEqual(statuses["accepted-after-decline"], .accepted)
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

    private func decode(invites: [(String, String)], users: String) throws -> CommunityInvitesResponse {
        let entries = invites.map { "\"\($0.0)\":\($0.1)" }.joined(separator: ",")
        let json = """
        {"results":[],"page_info":{"has_next_page":false,"end_cursor":null},
        "community_invites":{\(entries)},"users":\(users)}
        """
        return try JSONDecoder.vouchaFixtureDecoder.decode(CommunityInvitesResponse.self, from: Data(json.utf8))
    }
}
