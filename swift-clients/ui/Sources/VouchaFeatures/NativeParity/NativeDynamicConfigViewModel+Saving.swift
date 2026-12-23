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
            onNamespaceUpdated(response.namespace, nil)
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
        } catch let error where DynamicConfigSaveFailure.isSavedWithoutHistory(error) {
            await reloadApplied(client, namespace.replacingValue(value, of: field.name), field.name, generation)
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

    /// The write was applied: show it, then read the stored values back without sending it again.
    private func reloadApplied(
        _ client: APIClient,
        _ applied: DynamicConfigNamespace,
        _ savedField: String,
        _ generation: UUID
    ) async {
        onNamespaceUpdated(applied, savedField)
        if isCurrent(applied, generation) {
            apply(applied, savedField: savedField)
            errorMessage = .message(.extractedDynamicConfigFieldRowHistoryMissing)
        }
        let response: DynamicConfigNamespaceResponse? = try? await client
            .send(.dynamicConfigNamespace(applied.namespace))
        guard let fresh = response?.namespace else { return }
        onNamespaceUpdated(fresh, nil)
        guard isCurrent(applied, generation) else { return }
        apply(fresh, savedField: savedField)
        // The missing entry is the thing to report, so a failed history reload does not replace it.
        await reloadHistory(client, applied, generation, reportsFailure: false)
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
