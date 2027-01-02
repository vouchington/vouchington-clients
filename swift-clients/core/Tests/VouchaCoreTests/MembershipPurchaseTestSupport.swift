import Foundation
import VouchaCore
import VouchaModels
import XCTest

final class MembershipQueueKeys: MembershipIdempotencyKeys, @unchecked Sendable {
    var values: [String]
    private(set) var issued: [String] = []

    init(values: [String]) {
        self.values = values
    }

    func next() -> String {
        let key = values.removeFirst()
        issued.append(key)
        return key
    }
}

final class MembershipManualClock: MembershipPurchaseClock, @unchecked Sendable {
    var now: Date
    private(set) var sleeps: [TimeInterval] = []

    init(now: Date) {
        self.now = now
    }

    func sleep(seconds: TimeInterval) async throws {
        sleeps.append(seconds)
        now = now.addingTimeInterval(seconds)
    }
}

func pendingVerification(reason: String) throws -> NativeMembershipVerificationResponse {
    let body = """
    {"verification":{"created_at":"2026-09-09T12:00:00.000Z","id":"00000000-0000-7000-8000-000000000807","provider":"apple_app_store","reason_code":"\(
        reason
    )","status":"pending"}}
    """
    return try makeVouchaDecoder().decode(NativeMembershipVerificationResponse.self, from: Data(body.utf8))
}

struct MembershipSignallingClock: MembershipPurchaseClock {
    let signals: MembershipPurchaseSignals

    func sleep(seconds _: TimeInterval) async throws {
        signals.noteStoreUpdate()
        try Task.checkCancellation()
        XCTFail("The store update must cancel the active wait")
    }
}
