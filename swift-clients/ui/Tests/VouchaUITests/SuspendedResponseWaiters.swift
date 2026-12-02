import Foundation

/// Continuations parked by `CannedFeedURLProtocol.waitForSuspendedResponse`, resumed when the
/// protocol suspends a response. Not thread-safe on its own: every call is made while holding
/// `CannedFeedURLProtocol`'s class-level lock.
struct SuspendedResponseWaiters {
    struct Waiter {
        let path: String
        let minimumCount: Int
        let continuation: CheckedContinuation<Bool, Never>
        let timeout: Task<Void, Never>
    }

    private var waiters: [UUID: Waiter] = [:]

    mutating func add(_ waiter: Waiter, id: UUID) {
        waiters[id] = waiter
    }

    /// Removes and returns the waiter, or nil when it was already resumed.
    mutating func take(id: UUID) -> Waiter? {
        waiters.removeValue(forKey: id)
    }

    /// Removes and returns every waiter whose path now has enough suspended responses.
    mutating func takeSatisfied(path: String, count: Int) -> [Waiter] {
        let ids = waiters.filter { $0.value.path == path && $0.value.minimumCount <= count }.map(\.key)
        return ids.compactMap { waiters.removeValue(forKey: $0) }
    }

    mutating func takeAll() -> [Waiter] {
        defer { waiters = [:] }
        return Array(waiters.values)
    }

    static func resume(_ waiters: [Waiter], returning value: Bool) {
        for waiter in waiters {
            waiter.timeout.cancel()
            waiter.continuation.resume(returning: value)
        }
    }
}
