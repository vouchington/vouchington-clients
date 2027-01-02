import Foundation

public extension MembershipPurchaseSession {
    /// StoreKit has finished the accepted transactions. Refresh once after observing their server results.
    // periphery:ignore - AppleMembershipRestore invokes this from iOS outside the macOS index.
    func finishAppleRestore(
        _ submissions: [Result<MembershipVerificationSubmissionResult, Error>]
    ) async throws -> (complete: Bool, overview: NativeMembershipOverview) {
        var complete = true
        for submission in submissions {
            try transport.checkSession()
            do {
                var item = try submission.get().verification
                guard item.provider == "apple_app_store" else { throw MembershipPurchaseError.unexpectedResponse }
                if !MembershipVerificationPolling.isTerminal(status: item.status, reasonCode: item.reasonCode) {
                    item = try await terminalVerification(id: item.id, provider: item.provider)
                }
                if item.status != "verified" { complete = false }
            } catch is CancellationError {
                throw CancellationError()
            } catch {
                try transport.checkSession()
                complete = false
            }
        }

        try transport.checkSession()
        let overview = try await transport.membership()
        try transport.checkSession()
        return (complete, overview)
    }
}
