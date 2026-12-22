import Foundation

/// The bounded refresh of landing-page analytics that a worker is still computing.
public struct LandingPageAnalyticsPolling: Sendable {
    public enum Outcome: Equatable, Sendable {
        /// A refetch was no longer pending, or ended the sequence itself.
        case finished
        /// Still pending after the last delay.
        case gaveUp
        case cancelled
    }

    /// The wait before each refetch, matching the web client.
    public static let delays: [Duration] = [2, 4, 8, 16, 30, 30].map { .seconds($0) }

    private let sleep: @Sendable (Duration) async throws -> Void

    public init(
        sleep: @escaping @Sendable (Duration) async throws -> Void = { try await Task.sleep(for: $0) }
    ) {
        self.sleep = sleep
    }

    /// Waits and refetches until `refetch` returns `false` for "no longer pending" or the delays run out.
    /// Cancelling the calling task stops the sequence.
    @MainActor
    public func run(refetch: () async -> Bool) async -> Outcome {
        for delay in Self.delays {
            do {
                try await sleep(delay)
            } catch {
                return .cancelled
            }
            if Task.isCancelled { return .cancelled }
            let isStillPending = await refetch()
            if Task.isCancelled { return .cancelled }
            if !isStillPending { return .finished }
        }
        return .gaveUp
    }
}

public extension LandingPageAnalytics {
    /// Whether the numbers are still being computed. Only `status` decides it: signups can be
    /// non-zero while the other numbers are placeholders.
    var isPending: Bool {
        status == "pending"
    }
}
