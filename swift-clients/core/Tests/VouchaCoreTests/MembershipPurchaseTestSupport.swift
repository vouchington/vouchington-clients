import Foundation
import VouchaModels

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
