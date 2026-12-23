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
        // Every request below is refused once another account replaces the one signed in now.
        var attempt = AccountDeletionAttempt(
            client: client,
            ownerId: ownerId,
            sessionEpoch: client.sessionEpoch,
            invalidationGeneration: apiKeyRotationOwnerState.invalidationGeneration
        )
        accountDeletionInFlight = true
        defer { accountDeletionInFlight = false }
        statusMessage = nil
        do {
            guard let response = try await confirmAndDelete(&attempt) else {
                state = .loaded
                return
            }
            completeAccountDeletion(response, invalidationGeneration: attempt.invalidationGeneration)
        } catch is CancellationError where !attempt.mayHaveBeenSent {
            state = .loaded
        } catch AccountConfirmationError.contextChanged {
            state = .loaded
        } catch {
            // Anything after the request left may mean the server acted on it, so it is shown.
            // The account may already be deleted, so a lost session does not hide the failure.
            guard isStillSameAccount(attempt) || (attempt.mayHaveBeenSent && identity == nil) else { return }
            presentMutationFailure(error)
        }
    }
}

private struct AccountDeletionAttempt {
    let client: APIClient
    let ownerId: String
    let sessionEpoch: UInt64
    let invalidationGeneration: Int
    var mayHaveBeenSent = false
}

private extension SettingsViewModel {
    func isStillSameAccount(_ attempt: AccountDeletionAttempt) -> Bool {
        attempt.invalidationGeneration == apiKeyRotationOwnerState.invalidationGeneration &&
            identity?.id == attempt.ownerId
    }

    /// Asks again with a new proof when the server refuses one. Returns nil when the account changed.
    func confirmAndDelete(_ attempt: inout AccountDeletionAttempt) async throws -> DeleteAccountResponse? {
        guard let freshConfirmation else { throw AccountConfirmationError.unavailableMethod }
        while isStillSameAccount(attempt) {
            attempt.mayHaveBeenSent = false
            let proof = try await freshConfirmation.authorize(description: .settingsDeleteAccountReauthDescription)
            guard isStillSameAccount(attempt) else { return nil }
            state = .loading
            // The page can still show an account that is no longer signed in. A staff member may
            // delete other accounts without a proof, so check who would be asking, every time.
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
                state = .loaded
            }
        }
        return nil
    }

    func completeAccountDeletion(_ response: DeleteAccountResponse, invalidationGeneration: Int) {
        guard invalidationGeneration == apiKeyRotationOwnerState.invalidationGeneration else { return }
        state = .loaded
        statusMessage = .message(
            response.logout
                ? .nativeSwiftSettingsAccountDeleted
                : .nativeSwiftSettingsAccountDeletionRequested
        )
        if response.logout {
            invalidateApiKeyRotationOwner(ifGenerationMatches: invalidationGeneration)
            onLogoutRequired()
        }
    }
}
