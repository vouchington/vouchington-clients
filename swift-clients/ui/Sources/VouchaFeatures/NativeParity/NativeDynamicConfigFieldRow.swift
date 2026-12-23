import SwiftUI
import VouchaAPI
import VouchaDesignSystem
import VouchaLocalization

struct NativeDynamicConfigFieldRow: View {
    @Environment(\.locale)
    private var nativeUiLocale
    @Bindable
    var viewModel: NativeDynamicConfigViewModel
    let namespace: DynamicConfigNamespace
    let field: DynamicConfigField

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.sm) {
            HStack {
                Text(field.name.split(separator: "_").joined(separator: " ")).font(Typography.headline)
                Spacer()
                Text(UiMessages.string(.protocolValue(field.type.rawValue), locale: nativeUiLocale))
                    .font(Typography.caption)
                    .foregroundStyle(.secondary)
            }
            Text(field.description).font(Typography.subheadline).foregroundStyle(.secondary)
            editor
            if let conflict = viewModel.conflicts[field.name] {
                conflictNotice(conflict)
            }
            if let error = viewModel.validationErrors[field.name] {
                Text(UiMessages.string(error, locale: nativeUiLocale))
                    .font(Typography.caption)
                    .foregroundStyle(.red)
            }
        }
        .padding(Spacing.md)
        .background(Colors.background.opacity(0.75))
        .clipShape(RoundedRectangle(cornerRadius: 8))
    }

    @ViewBuilder
    private var editor: some View {
        switch field.type {
        case .boolean:
            Toggle(UiMessages.string(
                .nativeSwiftDynamicConfigFeatureFlagsGlobalValue,
                locale: nativeUiLocale
            ), isOn: Binding(
                get: {
                    if case let .boolean(value) = viewModel.conflicts[field.name]?.requested ?? field.value {
                        value
                    } else {
                        false
                    }
                },
                set: { value in Task { await viewModel.saveBoolean(field: field, value: value) } }
            ))
            .disabled(isEditingDisabled)
        case .string, .number:
            HStack {
                TextField(UiMessages.string(
                    .nativeSwiftDynamicConfigFeatureFlagsValue,
                    locale: nativeUiLocale
                ), text: Binding(
                    get: { viewModel.drafts[field.name] ?? "" },
                    set: { viewModel.drafts[field.name] = $0 }
                ))
                .textFieldStyle(.roundedBorder)
                .disabled(isEditingDisabled)
                Button(UiMessages.string(.nativeSwiftCommonSave, locale: nativeUiLocale)) {
                    Task { await viewModel.saveDraft(field: field) }
                }
                .disabled(isEditingDisabled)
            }
        }
    }

    private func conflictNotice(_ conflict: DynamicConfigFieldConflict) -> some View {
        HStack {
            Text(storedValueText(conflict.current))
                .font(Typography.subheadline)
                .foregroundStyle(.red)
            Button(UiMessages.string(.nativeSwiftCommonTryAgain, locale: nativeUiLocale)) {
                Task { await viewModel.retry(field: field) }
            }
            .disabled(isEditingDisabled)
        }
    }

    private func storedValueText(_ value: DynamicConfigValue) -> String {
        UiMessages.string(
            .message(.extractedDynamicConfigFieldRowStoredValue, textParameters: ["value": value.shownText]),
            locale: nativeUiLocale
        )
    }

    var isEditingDisabled: Bool {
        !namespace.canUpdate || viewModel.isSaving || viewModel.isSelecting
    }
}

extension DynamicConfigFieldConflict {
    /// The stored value of the saved setting, then each other setting as `name: value`.
    var storedValuesText: UiVerbatimText {
        let others = related.map { setting in
            UiVerbatimText.joined([.verbatim(setting.name), setting.value.shownText], separator: ": ")
        }
        return .joined([current.shownText] + others, separator: ", ")
    }
}

extension DynamicConfigValue {
    /// How a stored value reads in a message: booleans by their translated label.
    var shownText: UiVerbatimText {
        guard case let .boolean(enabled) = self else { return .verbatim(displayValue) }
        return .message(
            enabled
                ? .nativeSwiftDynamicConfigFeatureFlagsEnabled
                : .nativeSwiftDynamicConfigFeatureFlagsDisabled
        )
    }
}
