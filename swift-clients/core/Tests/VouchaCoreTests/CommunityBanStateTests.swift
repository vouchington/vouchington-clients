import Foundation
@testable import VouchaModels
import XCTest

final class CommunityBanStateTests: XCTestCase {
    private let now = Date(timeIntervalSince1970: 1_000_000)

    func testLiftedWinsThenExpiryThenActive() {
        // Offsets are seconds from `now`; nil leaves the field unset.
        let cases: [(lifted: TimeInterval?, expires: TimeInterval?, state: CommunityBanState)] = [
            (nil, nil, .active),
            (nil, 1, .active),
            (nil, 0, .expired),
            (nil, -1, .expired),
            (-1, nil, .lifted),
            (-1, 1, .lifted),
            (-2, -1, .lifted)
        ]
        for item in cases {
            XCTAssertEqual(
                ban(lifted: item.lifted, expires: item.expires).state(at: now),
                item.state,
                "lifted \(String(describing: item.lifted)), expires \(String(describing: item.expires))"
            )
        }
    }

    private func ban(lifted: TimeInterval?, expires: TimeInterval?) -> CommunityBan {
        CommunityBan(
            id: "ban-1", caseId: nil, communityId: "community-1", userId: "user-1", bannedById: nil, reason: nil,
            expiresAt: expires.map(now.addingTimeInterval), createdAt: now, updatedAt: now,
            liftedAt: lifted.map(now.addingTimeInterval), liftedById: nil
        )
    }
}
