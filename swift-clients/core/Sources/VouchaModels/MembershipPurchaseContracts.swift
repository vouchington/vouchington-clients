import Foundation

public enum MembershipPurchaseError: Error, Equatable {
    case unexpectedResponse, conflictingEvidence

    /// The adapter guarantees the store could not start payment. Cancellation and unknown results must not use this.
    case storeUnavailableBeforePayment

    /// The server has specified when to retry. Surface the hint without immediately repeating a request.
    case retryLater(statusCode: Int, retryAfter: String)
}

public enum MembershipIntentSubmission: Sendable {
    case created(NativeMembershipPurchaseIntentResponse)
    case conflict(NativeMembershipPurchaseConflict)
}

public enum MembershipVerificationSubmissionResult: Sendable {
    case created(NativeMembershipVerificationResponse)
    case replayed(NativeMembershipVerificationResponse)

    public var verification: NativeMembershipVerification {
        switch self {
        case let .created(response), let .replayed(response):
            response.verification
        }
    }

    public var replayed: Bool {
        if case .replayed = self {
            return true
        }
        return false
    }
}

public struct MembershipStorePurchase: Sendable {
    public let transactionIdentity: String
    public let evidence: DecodedJSONValue

    /// Finish the store transaction only after the server has accepted the evidence.
    let finishAfterAcceptance: @Sendable () async -> Void

    public init(
        transactionIdentity: String,
        evidence: DecodedJSONValue,
        finishAfterAcceptance: @escaping @Sendable () async -> Void
    ) {
        self.transactionIdentity = transactionIdentity
        self.evidence = evidence
        self.finishAfterAcceptance = finishAfterAcceptance
    }
}

public struct MembershipPurchaseOutcome: Equatable, Sendable {
    public let sheetRequested: Bool
    public let idempotencyKey: String
    public let refusal: MembershipPurchaseRefusal?
    public let eligibleAt: String?
    public let managementDestination: String?
    public let verificationStatus: String?
    public let verificationReason: String?
    public let replayed: Bool
}

public protocol MembershipPurchaseTransport: Sendable {
    /// Identifies a verified account at one API origin, even across new cookie sessions.
    var evidenceScope: String { get }
    func checkSession() throws
    func createIntent(_ body: NativeMembershipIntentBody) async throws -> MembershipIntentSubmission
    func submitVerification(
        _ body: NativeMembershipVerificationSubmission
    ) async throws -> MembershipVerificationSubmissionResult
    func verification(id: String) async throws -> NativeMembershipVerificationResponse
    func membership() async throws -> NativeMembershipOverview
}

public protocol MembershipStoreAdapter: Sendable {
    func purchase(launch: DecodedJSONValue) async throws -> MembershipStorePurchase
}

public protocol MembershipIdempotencyKeys: Sendable {
    func next() -> String
}

public protocol MembershipPurchaseClock: Sendable {
    func sleep(seconds: TimeInterval) async throws
}

public final class MembershipPurchaseSignals: @unchecked Sendable {
    private let lock = NSLock()
    private var generation: UInt64 = 0
    var revision: UInt64 {
        lock.withLock { generation }
    }

    private var sleepers: [UUID: Task<Void, Error>] = [:]

    public init() {}

    public func noteForeground() {
        let waiting = lock.withLock {
            generation &+= 1
            let waiting = sleepers
            sleepers.removeAll()
            return waiting
        }
        for task in waiting.values {
            task.cancel()
        }
    }

    public func noteStoreUpdate() {
        noteForeground()
    }

    func wait(after revision: UInt64, seconds: TimeInterval, clock: any MembershipPurchaseClock) async throws {
        let id = UUID()
        let task: Task<Void, Error>? = lock.withLock {
            guard generation == revision else { return nil }
            let task = Task { try await clock.sleep(seconds: seconds) }
            sleepers[id] = task
            return task
        }
        guard let task else { return }
        defer { _ = lock.withLock { sleepers.removeValue(forKey: id) } }
        do {
            try await withTaskCancellationHandler {
                try await task.value
            } onCancel: {
                task.cancel()
            }
        } catch is CancellationError {
            // A signal cancels only the timer. Cancellation of the caller still ends polling.
            try Task.checkCancellation()
            if lock.withLock({ sleepers[id] != nil }) { throw CancellationError() }
        }
    }
}
