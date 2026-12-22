import Foundation
import Observation
import VouchaAPI
import VouchaLocalization

@MainActor
@Observable
public final class NativeDynamicConfigViewModel {
    public private(set) var namespaces: [DynamicConfigNamespaceSummary] = []
    public internal(set) var selectedNamespace: DynamicConfigNamespace?
    public internal(set) var history: [DynamicConfigHistoryEntry] = []
    public private(set) var isLoading = false
    public internal(set) var isSaving = false
    public private(set) var isSelecting = false
    public internal(set) var errorMessage: UiVerbatimText?
    public internal(set) var feedbackMessage: UiVerbatimText?
    public var query = ""
    var draftState = DynamicConfigDraftState()
    public var drafts: [String: String] {
        get { draftState.drafts }
        set { draftState.drafts = newValue }
    }

    public var conflicts: [String: DynamicConfigFieldConflict] {
        draftState.conflicts
    }

    public private(set) var validationErrors: [String: UiVerbatimText] = [:]

    let client: APIClient?
    /// The second argument names the saved field when the other values may be out of date.
    let onNamespaceUpdated: @MainActor (DynamicConfigNamespace, String?) -> Void
    var selectionGeneration = UUID()

    public init(
        client: APIClient?,
        onNamespaceUpdated: @escaping @MainActor (DynamicConfigNamespace, String?) -> Void = { _, _ in }
    ) {
        self.client = client
        self.onNamespaceUpdated = onNamespaceUpdated
    }

    public var filteredNamespaces: [DynamicConfigNamespaceSummary] {
        let term = query.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !term.isEmpty else { return namespaces }
        return namespaces.filter {
            $0.label.localizedCaseInsensitiveContains(term)
                || $0.namespace.localizedCaseInsensitiveContains(term)
                || $0.description.localizedCaseInsensitiveContains(term)
        }
    }

    public func load() async {
        guard let client else { return }
        isLoading = true
        errorMessage = nil
        defer { isLoading = false }
        do {
            let response: DynamicConfigNamespacesResponse = try await client.send(.dynamicConfigNamespaces)
            namespaces = response.namespaces
            if selectedNamespace == nil, let first = response.namespaces.first {
                await select(first.namespace)
            }
        } catch {
            errorMessage = .message(.nativeSwiftDynamicConfigFeatureFlagsLoadFailed)
        }
    }

    public func select(_ namespace: String) async {
        guard let client else { return }
        let generation = UUID()
        selectionGeneration = generation
        isSelecting = true
        defer {
            if selectionGeneration == generation {
                isSelecting = false
            }
        }
        errorMessage = nil
        do {
            async let namespaceResponse: DynamicConfigNamespaceResponse = client
                .send(.dynamicConfigNamespace(namespace))
            async let historyResponse: DynamicConfigHistoryResponse = client.send(.dynamicConfigHistory(namespace))
            let (detail, history) = try await (namespaceResponse, historyResponse)
            guard selectionGeneration == generation else { return }
            draftState.load(
                detail.namespace,
                isRefresh: selectedNamespace?.namespace == detail.namespace.namespace
            )
            selectedNamespace = detail.namespace
            self.history = history.history
            validationErrors = [:]
            feedbackMessage = nil
        } catch {
            guard selectionGeneration == generation else { return }
            errorMessage = .message(.nativeSwiftDynamicConfigFeatureFlagsLoadFailed)
        }
    }

    public func saveBoolean(field: DynamicConfigField, value: Bool) async {
        await save(field: field, value: .boolean(value))
    }

    public func saveDraft(field: DynamicConfigField) async {
        guard let draft = drafts[field.name], let value = validatedValue(draft, for: field) else { return }
        await save(field: field, value: value)
    }

    /// Sends the refused change again, comparing against the current value now shown.
    public func retry(field: DynamicConfigField) async {
        guard let conflict = conflicts[field.name] else { return }
        if field.type == .boolean {
            await save(field: field, value: conflict.requested)
        } else {
            await saveDraft(field: field)
        }
    }

    func setValidationError(_ message: UiVerbatimText?, for fieldName: String) {
        validationErrors[fieldName] = message
    }
}
