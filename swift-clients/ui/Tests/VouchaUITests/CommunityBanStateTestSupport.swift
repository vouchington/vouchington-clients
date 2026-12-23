import Foundation
@testable import VouchaModels
import XCTest

/// A clock a test can move past a ban's expiry.
final class CommunityBanTestClock: @unchecked Sendable {
    private let lock = NSLock()
    private var date = Date(timeIntervalSince1970: 1_800_000_000)

    var now: Date {
        lock.withLock { date }
    }

    func advance(by interval: TimeInterval) {
        lock.withLock { date += interval }
    }
}

func makeCommunityBan(id: String, userId: String = "user-1") -> CommunityBan {
    CommunityBan(
        id: id, caseId: nil, communityId: "community-1", userId: userId, bannedById: nil, reason: nil,
        expiresAt: nil, createdAt: Date(timeIntervalSince1970: 0), updatedAt: Date(timeIntervalSince1970: 0),
        liftedAt: nil, liftedById: nil
    )
}
