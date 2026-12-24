import Foundation

/// Thrown when an awaited event did not happen within its time limit.
public struct EventWaitTimeout: LocalizedError, CustomStringConvertible {
    public let awaited: String
    public let limit: Duration

    public var description: String {
        "Timed out after \(limit) waiting for \(awaited)"
    }

    public var errorDescription: String? {
        description
    }
}

/// Returns once `happened` is true, for an event that another thread or actor brings about.
/// It sleeps between checks, so work queued on the caller's actor runs too.
/// Throws `EventWaitTimeout`, naming `awaited`, after `limit`.
public func waitForEvent(
    _ awaited: String,
    within limit: Duration = .seconds(10),
    isolation _: isolated (any Actor)? = #isolation,
    until happened: () async -> Bool
) async throws {
    let deadline = ContinuousClock.now + limit
    while await !happened() {
        guard ContinuousClock.now < deadline else {
            throw EventWaitTimeout(awaited: awaited, limit: limit)
        }
        try await Task.sleep(for: .milliseconds(2))
    }
}
