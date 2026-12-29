import Foundation
import VouchaAPI
import VouchaLocalization
import VouchaModels

extension SignInFactorSettings {
    /// The server lists method IDs, not platform credential IDs. Names and counts cannot prove a match.
    func checkInterruptedPasskey() async {
        guard isCurrent, !Task.isCancelled, !needsPasskeyCheck || !self[.passkey].isLoading else { return }
        needsPasskeyCheck = true
        self[.passkey].reset()
        guard let request = self[.passkey].beginNextPage() else { return }
        do {
            let marker = try recovery.pending()
            var items: [SignInFactor] = []
            var after: String?
            let pageLimit = 100
            var seen: Set<String> = []
            while true {
                let page: Page<SignInFactor> = try await client.send(
                    .signInFactors(.passkey, after: after), expectedSessionEpoch: epoch
                )
                try Task.checkCancellation()
                guard isCurrent, self[.passkey].isCurrent(request) else { return }
                guard page.results.allSatisfy({ !$0.id.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty }) else {
                    throw AccountConfirmationError.unavailableMethod
                }
                items.append(contentsOf: page.results)
                guard page.pageInfo.hasNextPage else { break }
                guard seen.count + 1 < pageLimit, let next = page.pageInfo.endCursor,
                      !next.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty, seen.insert(next).inserted else {
                    throw AccountConfirmationError.unavailableMethod
                }
                after = next
            }
            passkeyNotice = nil
            if let marker {
                try recovery.clear(marker.id)
                passkeyNotice = marker.refused ? .settingsPasskeyRegistrationRefused :
                    .settingsPasskeyRegistrationUnknown
            }
            self[.passkey].complete(request, items: items, endCursor: nil, hasNextPage: false)
            needsPasskeyCheck = false
        } catch {
            guard self[.passkey].cancel(request), isCurrent else { return }
            passkeyNotice = .settingsPasskeyRegistrationCheckFailed
        }
    }
}
