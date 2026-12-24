import Foundation
import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

extension SettingsViewModel {
    func refreshApiKeysAfterRotation(
        _ response: SettingsApiKeyResponse,
        originalId: String,
        context: ApiKeyRotationContext,
        client: APIClient
    ) async {
        apiKeyRotationOwnerState.listVersion += 1
        // A reload that started before this point can no longer apply its list; one that starts later
        // is newer than this read.
        let loadGeneration = settingsLoadGeneration
        do {
            let page: SettingsListResponse<ApiKey> = try await client.send(.myApiKeys())
            guard loadGeneration == settingsLoadGeneration,
                  context.secretOperationGeneration == apiKeyRotationOwnerState.secretOperationGeneration,
                  context.ownerId == identity?.id else { return }
            replaceApiKeyPage(page)
        } catch {
            if isUnauthorized(error) {
                guard context.secretOperationGeneration == apiKeyRotationOwnerState.secretOperationGeneration
                else { return }
                failCurrentApiKeyCredentialAsUnauthorized(ifGenerationMatches: context.invalidationGeneration)
                return
            }
            guard !Task.isCancelled,
                  loadGeneration == settingsLoadGeneration,
                  context.secretOperationGeneration == apiKeyRotationOwnerState.secretOperationGeneration,
                  context.ownerId == identity?.id else { return }
            apiKeyPagination.invalidateRequestsPreservingPage()
            apiKeyPagination.replaceItems(
                [response.apiKey] + apiKeyPagination.items.filter { $0.id != originalId && $0.id != response.apiKey.id }
            )
        }
    }

    func recoverApiKeysAfterCreationFailure(
        _ error: Error, sent: Bool, context: ApiKeyRotationContext, client: APIClient
    ) async {
        let resultUnknown = sent && VouchaError.leavesResultUnknown(error)
        guard context.secretOperationGeneration == apiKeyRotationOwnerState.secretOperationGeneration else { return }
        if isUnauthorized(error) {
            failCurrentApiKeyCredentialAsUnauthorized(ifGenerationMatches: context.invalidationGeneration)
            return
        }
        guard context.invalidationGeneration == apiKeyRotationOwnerState.invalidationGeneration,
              context.ownerId == identity?.id else { return }
        let apiError = (error as? VouchaError) ?? .unexpected(error.localizedDescription)
        statusMessage = resultUnknown
            ? .message(.nativeApiKeysResultUnknown)
            : apiError.errorDescription.map(UiVerbatimText.verbatim)
        state = .error(apiError)
        if resultUnknown { await refreshApiKeysAfterFailure(context, resultUnknown: true, client: client) }
    }

    func recoverApiKeysAfterRotationFailure(
        _ error: Error, sent: Bool, context: ApiKeyRotationContext
    ) async {
        let resultUnknown = sent && VouchaError.leavesResultUnknown(error)
        if isUnauthorized(error) {
            guard context.secretOperationGeneration == apiKeyRotationOwnerState.secretOperationGeneration
            else { return }
            failCurrentApiKeyCredentialAsUnauthorized(ifGenerationMatches: context.invalidationGeneration)
            return
        }
        // A newer load does not make an unknown result known, so it is still said.
        guard resultUnknown || context.loadGeneration == settingsLoadGeneration,
              context.secretOperationGeneration == apiKeyRotationOwnerState.secretOperationGeneration,
              context.ownerId == identity?.id,
              let client else { return }
        statusMessage = resultUnknown ? .message(.nativeApiKeysResultUnknown) : apiKeyRotationFailureMessage(error)
        await refreshApiKeysAfterFailure(context, resultUnknown: resultUnknown, client: client)
    }

    /// Reads the list again and leaves the failure message as it is.
    func refreshApiKeysAfterFailure(
        _ context: ApiKeyRotationContext, resultUnknown: Bool, client: APIClient
    ) async {
        apiKeyRotationOwnerState.listVersion += 1
        let loadGeneration = settingsLoadGeneration
        do {
            let page: SettingsListResponse<ApiKey> = try await client.send(.myApiKeys())
            guard loadGeneration == settingsLoadGeneration,
                  context.secretOperationGeneration == apiKeyRotationOwnerState.secretOperationGeneration,
                  context.ownerId == identity?.id else { return }
            replaceApiKeyPage(page)
        } catch {
            if isUnauthorized(error) {
                guard context.secretOperationGeneration == apiKeyRotationOwnerState.secretOperationGeneration
                else { return }
                failCurrentApiKeyCredentialAsUnauthorized(ifGenerationMatches: context.invalidationGeneration)
                // Signing in again must not hide that a key may exist.
                if resultUnknown { statusMessage = .message(.nativeApiKeysResultUnknown) }
            }
        }
    }

    private func isUnauthorized(_ error: Error) -> Bool {
        guard let apiError = error as? VouchaError else { return false }
        if case .unauthorized = apiError { return true }
        return false
    }

    private func apiKeyRotationFailureMessage(_ error: Error) -> UiVerbatimText {
        guard let apiError = error as? VouchaError else { return .verbatim(error.localizedDescription) }
        switch apiError {
        case .notFound, .api(statusCode: 404, _), .apiMessage(statusCode: 404, _, _):
            return .message(.nativeApiKeysRotationNotFound)
        case .api(statusCode: 409, _), .apiMessage(statusCode: 409, _, _):
            return .message(.nativeApiKeysRotationConflict)
        default: return .verbatim(apiError.localizedDescription)
        }
    }

}
