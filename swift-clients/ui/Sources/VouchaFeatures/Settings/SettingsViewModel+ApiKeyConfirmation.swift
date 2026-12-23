import Foundation
import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

public extension SettingsViewModel {
    func createApiKey() async {
        guard let client else { return }
        guard !apiKeySecretOperationInFlight, latestRawAPIKey == nil else { return }
        guard canCreateApiKey else {
            statusMessage = .message(.nativeCredentialsInvalidSelection)
            return
        }
        guard let ownerId = identity?.id else { return }
        let invalidationGeneration = apiKeyRotationOwnerState.invalidationGeneration
        let secretOperationGeneration = beginApiKeySecretOperation()
        apiKeySecretOperationInFlight = true
        apiKeyCreationInFlight = true
        defer { finishApiKeyCreation(invalidationGeneration, secretOperationGeneration) }
        // Read the member's choices before the confirmation so what they asked for is what is sent.
        let label = apiKeyLabel
        let type = apiKeyType
        let permissions = apiKeyScopeSelection.permissions
        let lifetime: ApiKeyLifetimeChoice = apiKeyLifetimeDays.map { .days($0) } ?? .unlimited
        statusMessage = nil
        // Set while this attempt is the one that put the screen into its loading state.
        var ownedLoading: Int?
        // A failure before the request is sent changes nothing on the server.
        var sent = false
        do {
            let response = try await sendWithFreshApiKeyProof(
                client: client,
                isCurrent: { isCurrentApiKeyOperation(invalidationGeneration, secretOperationGeneration) },
                endpoint: { proof in
                    ownedLoading = isLoading ? nil : settingsLoadGeneration
                    sent = true
                    state = .loading
                    return .createMyApiKey(
                        label: label, type: type, permissions: permissions, lifetime: lifetime, reAuthToken: proof
                    )
                },
                onRefused: {
                    sent = false
                    if ownedLoading == settingsLoadGeneration { state = .loaded }
                }
            )
            guard let response else { return }
            handleApiKeyCreationSuccess(
                response,
                ownerId: ownerId,
                invalidationGeneration: invalidationGeneration,
                secretOperationGeneration: secretOperationGeneration
            )
        } catch {
            await recoverApiKeysAfterCreationFailure(
                error,
                resultUnknown: sent && VouchaError.leavesResultUnknown(error),
                context: ApiKeyRotationContext(
                    ownerId: ownerId,
                    loadGeneration: settingsLoadGeneration,
                    invalidationGeneration: invalidationGeneration,
                    secretOperationGeneration: secretOperationGeneration
                ),
                client: client
            )
        }
    }

    func rotateApiKey(id: String) async {
        guard !apiKeySecretOperationInFlight, latestRawAPIKey == nil else { return }
        guard apiKeyRotationOwnerState.identityConfirmed,
              let client, let ownerId = identity?.id, let key = apiKeys.first(where: { $0.id == id }),
              canRotateApiKey(key) else { return }
        let invalidationGeneration = apiKeyRotationOwnerState.invalidationGeneration
        let secretOperationGeneration = beginApiKeySecretOperation()
        apiKeySecretOperationInFlight = true
        apiKeyRotationInFlight.insert(id)
        statusMessage = nil
        defer {
            finishApiKeySecretOperation(
                invalidationGeneration: invalidationGeneration,
                secretOperationGeneration: secretOperationGeneration
            )
            if isCurrentApiKeyOperation(invalidationGeneration, secretOperationGeneration) {
                apiKeyRotationInFlight.remove(id)
            }
        }
        // The load generation is read when the request leaves, so a reload that ran during the
        // confirmation does not suppress the refreshed list or the failure message.
        var context = ApiKeyRotationContext(
            ownerId: ownerId,
            loadGeneration: settingsLoadGeneration,
            invalidationGeneration: invalidationGeneration,
            secretOperationGeneration: secretOperationGeneration
        )
        var sent = false
        do {
            let response = try await sendWithFreshApiKeyProof(
                client: client,
                isCurrent: { isCurrentApiKeyOperation(invalidationGeneration, secretOperationGeneration) },
                endpoint: { proof in
                    context.loadGeneration = settingsLoadGeneration
                    sent = true
                    return .rotateMyApiKey(id: id, reAuthToken: proof)
                },
                onRefused: { sent = false }
            )
            guard let response, publishOrHoldApiKeyRotationSecret(
                response.rawKey,
                ownerId: context.ownerId,
                invalidationGeneration: context.invalidationGeneration,
                secretOperationGeneration: context.secretOperationGeneration
            ) else { return }
            statusMessage = .message(.nativeApiKeysRotated)
            await refreshApiKeysAfterRotation(
                response,
                originalId: id,
                context: context,
                client: client
            )
        } catch {
            await recoverApiKeysAfterRotationFailure(
                error, resultUnknown: sent && VouchaError.leavesResultUnknown(error), context: context
            )
        }
    }
}

private extension SettingsViewModel {
    func isCurrentApiKeyOperation(_ invalidationGeneration: Int, _ secretOperationGeneration: Int) -> Bool {
        invalidationGeneration == apiKeyRotationOwnerState.invalidationGeneration &&
            secretOperationGeneration == apiKeyRotationOwnerState.secretOperationGeneration
    }

    func finishApiKeyCreation(_ invalidationGeneration: Int, _ secretOperationGeneration: Int) {
        finishApiKeySecretOperation(
            invalidationGeneration: invalidationGeneration,
            secretOperationGeneration: secretOperationGeneration
        )
        if isCurrentApiKeyOperation(invalidationGeneration, secretOperationGeneration) {
            apiKeyCreationInFlight = false
        }
    }

    func sendWithFreshApiKeyProof(
        client: APIClient,
        isCurrent: () -> Bool,
        endpoint: (String) -> Endpoint,
        onRefused: () -> Void = {}
    ) async throws -> SettingsApiKeyResponse? {
        guard let freshConfirmation else { throw AccountConfirmationError.unavailableMethod }
        return try await freshConfirmation.sendConfirmed(
            client: client,
            description: .settingsApiKeysReauthDescription,
            isCurrent: isCurrent,
            onRefused: onRefused,
            endpoint: endpoint
        )
    }
}
