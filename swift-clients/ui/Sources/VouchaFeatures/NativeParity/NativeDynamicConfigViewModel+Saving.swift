import Foundation
import VouchaAPI
import VouchaLocalization

extension NativeDynamicConfigViewModel {
    func save(field: DynamicConfigField, value: DynamicConfigValue) async {
        guard let client, let namespace = selectedNamespace, namespace.canUpdate, !isSaving, !isSelecting
        else {
            return
        }
        let generation = selectionGeneration
        let loadedField = namespace.fields.first { $0.name == field.name } ?? field
        isSaving = true
        defer { isSaving = false }
        errorMessage = nil
        feedbackMessage = nil
        do {
            let response: DynamicConfigUpdateResponse = try await client.send(
                .updateDynamicConfigNamespace(
                    namespace.namespace,
                    field: field.name,
                    value: value,
                    expected: draftState.expected(for: loadedField)
                )
            )
            onNamespaceUpdated(response.namespace)
            guard isCurrent(namespace, generation) else { return }
            apply(response.namespace, savedField: field.name)
            guard response.changed else {
                feedbackMessage = .message(.nativeSwiftDynamicConfigFeatureFlagsNoChange)
                return
            }
            feedbackMessage = .message(.nativeSwiftDynamicConfigFeatureFlagsUpdated)
            await reloadHistory(client, namespace, generation)
        } catch let conflict as DynamicConfigConflictFailure {
            guard isCurrent(namespace, generation) else { return }
            show(conflict, field: field.name, requested: value)
        } catch let error where DynamicConfigSaveFailure.isSavedNotApplied(error) {
            await reloadSaved(client, namespace.replacingValue(value, of: field.name), field.name, value, generation)
        } catch {
            if isCurrent(namespace, generation) {
                errorMessage = .message(.nativeSwiftDynamicConfigFeatureFlagsUpdateFailed)
            }
        }
    }

    private func show(_ conflict: DynamicConfigConflictFailure, field: String, requested: DynamicConfigValue) {
        guard let current = conflict.value(of: field) else {
            errorMessage = .message(.nativeSwiftDynamicConfigFeatureFlagsUpdateFailed)
            return
        }
        let refused = DynamicConfigFieldConflict(
            requested: requested,
            current: current,
            related: conflict.related(to: field)
        )
        draftState.recordConflict(field: field, refused)
        errorMessage = .message(
            .extractedDynamicConfigFieldRowConflict,
            textParameters: ["value": refused.storedValuesText]
        )
    }

    /// The value is stored but not in effect yet. Reading the namespace makes the server try again, so the
    /// save is not sent twice. Only the values that read returns are published to the rest of the app.
    private func reloadSaved(
        _ client: APIClient,
        _ saved: DynamicConfigNamespace,
        _ savedField: String,
        _ value: DynamicConfigValue,
        _ generation: UUID
    ) async {
        if isCurrent(saved, generation) {
            apply(saved, savedField: savedField)
            errorMessage = .message(.extractedDynamicConfigFieldRowNotApplied)
        }
        let response: DynamicConfigNamespaceResponse? = try? await client
            .send(.dynamicConfigNamespace(saved.namespace))
        guard let fresh = response?.namespace else { return }
        onNamespaceUpdated(fresh)
        guard isCurrent(saved, generation) else { return }
        apply(fresh, savedField: savedField)
        let inEffect = fresh.config[savedField] == value
        if inEffect {
            errorMessage = nil
            feedbackMessage = .message(.nativeSwiftDynamicConfigFeatureFlagsUpdated)
        }
        // While the value is not in effect, that is the thing to report, not a failed history reload.
        await reloadHistory(client, saved, generation, reportsFailure: inEffect)
    }

    private func reloadHistory(
        _ client: APIClient,
        _ namespace: DynamicConfigNamespace,
        _ generation: UUID,
        reportsFailure: Bool = true
    ) async {
        do {
            let response: DynamicConfigHistoryResponse = try await client.send(
                .dynamicConfigHistory(namespace.namespace)
            )
            guard isCurrent(namespace, generation) else { return }
            history = response.history
        } catch {
            if reportsFailure, isCurrent(namespace, generation) {
                errorMessage = .message(.nativeSwiftDynamicConfigFeatureFlagsUpdatedHistoryFailed)
            }
        }
    }

    private func apply(_ namespace: DynamicConfigNamespace, savedField: String) {
        draftState.applySaved(namespace, field: savedField)
        selectedNamespace = namespace
    }

    private func isCurrent(_ namespace: DynamicConfigNamespace, _ generation: UUID) -> Bool {
        selectionGeneration == generation && selectedNamespace?.namespace == namespace.namespace
    }
}
