import Foundation

public extension MembershipPurchaseSession {
    /// Observe accepted transactions independently so a pending purchase cannot hide a settled plan.
    func finishAppleRestore(
        _ submissions: [Result<MembershipVerificationSubmissionResult, Error>],
        progress: @MainActor @Sendable (NativeMembershipOverview) -> Void = { _ in }
    ) async throws -> (complete: Bool, overview: NativeMembershipOverview) {
        try transport.checkSession()
        var complete = true
        try await withThrowingTaskGroup(of: Bool.self) { group in
            for submission in submissions {
                group.addTask {
                    do {
                        try transport.checkSession()
                        var item = try submission.get().verification
                        guard item.provider == "apple_app_store" else { return false }
                        if !MembershipVerificationPolling.isTerminal(status: item.status, reasonCode: item.reasonCode) {
                            item = try await terminalVerification(id: item.id, provider: item.provider)
                        }
                        return item.status == "verified"
                    } catch is CancellationError {
                        throw CancellationError()
                    } catch {
                        try transport.checkSession()
                        return false
                    }
                }
            }
            for try await verified in group {
                try transport.checkSession()
                if !verified {
                    complete = false
                } else if !group.isEmpty, let overview = try? await transport.membership() {
                    try transport.checkSession()
                    try Task.checkCancellation()
                    await progress(overview)
                }
            }
        }
        try transport.checkSession()
        try Task.checkCancellation()
        let overview = try await transport.membership()
        try transport.checkSession()
        return (complete, overview)
    }
}
