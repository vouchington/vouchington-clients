import Foundation
import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

public extension SettingsViewModel {
    var hasTypedDeletionPhrase: Bool {
        deleteConfirmation.trimmingCharacters(in: .whitespacesAndNewlines).lowercased() == "delete my account"
    }

    /// Asks the member to confirm, then deletes the account they typed the phrase for.
    func deleteAccount() async {
        guard let client, let ownerId = identity?.id, !accountDeletionInFlight else { return }
        guard hasTypedDeletionPhrase else {
            statusMessage = .message(.nativeSwiftSettingsTypeDeleteToConfirm)
            return
        }
        // Pinned before anything suspends: every dialog and request belongs to the session that asked.
        guard let session = client.accountConfirmationContext() else { return }
        var attempt = AccountDeletionAttempt(
            client: client,
            ownerId: ownerId,
            session: session,
            sessionEpoch: client.sessionEpoch,
            invalidationGeneration: apiKeyRotationOwnerState.invalidationGeneration
        )
        accountDeletionInFlight = true
        defer { accountDeletionInFlight = false }
        statusMessage = nil
        do {
            guard let response = try await confirmAndDelete(&attempt) else {
                settleDeletionState()
                return
            }
            completeAccountDeletion(response, ownerId: attempt.ownerId)
        } catch is CancellationError where !attempt.mayHaveBeenSent {
            settleDeletionState()
        } catch AccountConfirmationError.contextChanged {
            settleDeletionState()
        } catch {
            // Anything after the request left may mean the server acted on it, so it is shown.
            // The account may already be deleted, so a lost session does not hide the failure.
            guard isShowingAccount(attempt.ownerId), attempt.mayHaveBeenSent ||
                attempt.invalidationGeneration == apiKeyRotationOwnerState.invalidationGeneration else { return }
            presentMutationFailure(error)
        }
    }
}

private struct AccountDeletionAttempt {
    let client: APIClient
    let ownerId: String
    let session: AccountConfirmationContext
    let sessionEpoch: UInt64
    let invalidationGeneration: Int
    var mayHaveBeenSent = false
}

private extension SettingsViewModel {
    /// A reload clears `identity` until it answers, so only another account's identity is a change.
    func isShowingAccount(_ ownerId: String) -> Bool {
        identity == nil || identity?.id == ownerId
    }

    /// The live session decides: the page changes only when Settings reloads.
    func isStillSameAccount(_ attempt: AccountDeletionAttempt) -> Bool {
        attempt.client.accountConfirmationContext() == attempt.session &&
            attempt.invalidationGeneration == apiKeyRotationOwnerState.invalidationGeneration &&
            isShowingAccount(attempt.ownerId)
    }

    /// Leaves a reload that is still running to set the page state.
    func settleDeletionState() {
        if identity != nil { state = .loaded }
    }

    /// Asks again with a new proof when the server refuses one. Returns nil when the account changed.
    func confirmAndDelete(_ attempt: inout AccountDeletionAttempt) async throws -> DeleteAccountResponse? {
        guard let freshConfirmation else { throw AccountConfirmationError.unavailableMethod }
        while isStillSameAccount(attempt) {
            attempt.mayHaveBeenSent = false
            let proof = try await freshConfirmation.authorize(description: .settingsDeleteAccountReauthDescription)
            guard isStillSameAccount(attempt) else { return nil }
            state = .loading
            // The page can still show an account that is no longer signed in, so check who would be
            // asking, every time.
            let signedIn: SettingsIdentityResponse = try await attempt.client.send(
                .myIdentity, expectedSessionEpoch: attempt.sessionEpoch
            )
            guard signedIn.identity.id == attempt.ownerId, isStillSameAccount(attempt) else { return nil }
            attempt.mayHaveBeenSent = true
            do {
                return try await attempt.client.send(
                    .deleteUser(idOrSlug: attempt.ownerId, reAuthToken: proof),
                    expectedSessionEpoch: attempt.sessionEpoch
                )
            } catch let error as VouchaError where error.isMfaReauthRequired {
                settleDeletionState()
            }
        }
        return nil
    }

    func completeAccountDeletion(_ response: DeleteAccountResponse, ownerId: String) {
        // A reload can find the deleted session already gone and clear the identity. Only another
        // account being signed in makes this answer stale.
        guard isShowingAccount(ownerId) else { return }
        state = .loaded
        statusMessage = .message(
            response.logout
                ? .nativeSwiftSettingsAccountDeleted
                : .nativeSwiftSettingsAccountDeletionRequested
        )
        if response.logout {
            invalidateApiKeyRotationOwner()
            onLogoutRequired()
        }
    }
}
