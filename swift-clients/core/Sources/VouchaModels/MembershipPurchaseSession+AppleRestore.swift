import Foundation
import VouchaCore

/// Only these fixed labels may leave restore handling. Provider payloads can contain signed evidence.
public enum AppleRestoreFailure: String, Error, Sendable {
    case catalogChanged, missingAccountToken, store, verification, conflictingEvidence, rejected
    case network, rateLimited, unavailable, mixed

    public init?(classifying error: Error) {
        switch error {
        case is CancellationError, VouchaError.cancelled:
            return nil
        case let cause as AppleRestoreFailure:
            self = cause
        case MembershipPurchaseError.storeUnavailableBeforePayment:
            self = .store
        case MembershipPurchaseError.unexpectedResponse:
            self = .verification
        case MembershipPurchaseError.conflictingEvidence:
            self = .conflictingEvidence
        case let cause as URLError, let VouchaError.network(cause):
            guard cause.code != .cancelled else { return nil }
            self = .network
        case let VouchaError.api(status, _), let VouchaError.apiMessage(status, _, _),
             let MembershipPurchaseError.retryLater(status, _):
            self = Self.httpFailure(status)
        default: self = .verification
        }
    }

    private static func httpFailure(_ status: Int) -> Self {
        switch status {
        case 408: .network
        case 429: .rateLimited
        case 500 ... 599: .unavailable
        default: .verification
        }
    }

    public func record() {
        VouchaLogger(category: "AppleMembershipRestore").error(rawValue)
    }
}

public extension MembershipPurchaseSession {
    /// Observe accepted transactions independently so a pending purchase cannot hide a settled plan.
    func finishAppleRestore(
        _ submissions: [Result<MembershipVerificationSubmissionResult, Error>],
        progress: @MainActor @Sendable (NativeMembershipOverview) -> Void = { _ in }
    ) async throws -> (failure: AppleRestoreFailure?, overview: NativeMembershipOverview) {
        try transport.checkSession()
        var failure: AppleRestoreFailure?
        try await withThrowingTaskGroup(of: AppleRestoreFailure?.self) { group in
            for submission in submissions {
                group.addTask { try await observeAppleRestore(submission) }
            }
            for try await result in group {
                try transport.checkSession()
                if let result {
                    result.record()
                    failure = failure == nil || failure == result ? result : .mixed
                } else if !group.isEmpty {
                    try await refreshAppleProgress(progress)
                }
            }
        }
        try transport.checkSession()
        try Task.checkCancellation()
        let overview = try await transport.membership()
        try transport.checkSession()
        return (failure, overview)
    }

    private func observeAppleRestore(
        _ submission: Result<MembershipVerificationSubmissionResult, Error>
    ) async throws -> AppleRestoreFailure? {
        do {
            try transport.checkSession()
            var item = try submission.get().verification
            guard item.provider == "apple_app_store" else { return .verification }
            if !MembershipVerificationPolling.isTerminal(status: item.status, reasonCode: item.reasonCode) {
                item = try await terminalVerification(id: item.id, provider: item.provider)
            }
            return item.status == "verified" ? nil : .rejected
        } catch {
            try transport.checkSession()
            guard let failure = AppleRestoreFailure(classifying: error) else { throw CancellationError() }
            return failure
        }
    }

    private func refreshAppleProgress(
        _ progress: @MainActor @Sendable (NativeMembershipOverview) -> Void
    ) async throws {
        do {
            let overview = try await transport.membership()
            try transport.checkSession()
            try Task.checkCancellation()
            await progress(overview)
        } catch {
            try transport.checkSession()
            guard let failure = AppleRestoreFailure(classifying: error) else { throw CancellationError() }
            failure.record()
        }
    }
}
