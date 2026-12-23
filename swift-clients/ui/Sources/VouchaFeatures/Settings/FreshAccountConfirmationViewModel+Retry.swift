import Foundation
import VouchaAPI
import VouchaCore
import VouchaLocalization

extension FreshAccountConfirmationViewModel {
    /// Sends a protected change with a new one-use proof, and asks the member again when the server
    /// refuses it. Every attempt belongs to the session that is signed in when this is called.
    /// Returns nil when nothing was changed: the member cancelled, or the session or screen moved on.
    func sendConfirmed<Response: Decodable & Sendable>(
        client: APIClient,
        description: UiMessageKey,
        isCurrent: () -> Bool,
        onRefused: () -> Void = {},
        endpoint: (String) -> Endpoint
    ) async throws -> Response? {
        guard let session = client.accountConfirmationContext() else { return nil }
        func isStillWanted() -> Bool {
            isCurrent() && client.accountConfirmationContext() == session
        }
        while isStillWanted() {
            let proof: String
            do {
                proof = try await authorize(description: description)
            } catch is CancellationError {
                return nil
            } catch AccountConfirmationError.contextChanged {
                return nil
            }
            guard isStillWanted() else { return nil }
            do {
                return try await client.send(endpoint(proof))
            } catch let error as VouchaError where error.isMfaReauthRequired {
                onRefused()
            }
        }
        return nil
    }
}
