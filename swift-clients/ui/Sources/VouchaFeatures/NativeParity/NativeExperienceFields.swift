import SwiftUI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

struct NativeExperienceFields: View {
    @Environment(\.locale)
    var nativeUiLocale
    @Bindable
    var viewModel: NativePostComposeViewModel

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.sm) {
            subjectFields
            ExperienceTopicPicker(viewModel: viewModel)
            if viewModel.experience.topics.isEmpty {
                Text(label(.sharedExperienceTemplateFormTopicRequired))
            } else if viewModel.experience.topics.first?.template == nil, viewModel.followUp == nil {
                Text(label(.sharedExperienceTemplateFormFreeFormOnly))
            }
            formatPicker
            Picker(label(.sharedExperienceTemplateFormDatePrecision), selection: $viewModel.experience.monthOnly) {
                Text(label(.sharedExperienceTemplateFormDay)).tag(false)
                Text(label(.sharedExperienceTemplateFormMonth)).tag(true)
            }
            DatePicker(
                label(.sharedExperienceTemplateFormDate),
                selection: $viewModel.experience.date,
                displayedComponents: .date
            )
            if let template = viewModel.submittedExperienceTemplateKey {
                choice(
                    .sharedExperienceTemplateFormAttempt,
                    placeholder: .sharedExperienceTemplateFormSelectAttempt,
                    options: template.attempts.keys.sorted(),
                    selection: $viewModel.experience.attempt
                )
                choice(
                    .sharedExperienceTemplateFormOutcome,
                    placeholder: .sharedExperienceTemplateFormSelectOutcome,
                    options: template.attempts[viewModel.experience.attempt]?.sorted() ?? [],
                    selection: $viewModel.experience.result
                )
                .disabled(viewModel.experience.attempt.isEmpty)
                if template.takesFinancialFields {
                    ExperienceFinanceFields(values: $viewModel.experience.finances, template: template)
                        .disabled(viewModel.profileState.loading)
                    saveOptions
                }
            } else {
                TextField(label(.sharedExperienceTemplateFormOutcomeText), text: $viewModel.experience.outcomeText)
                if viewModel.experience.outcomeText.unicodeScalars.count > 140 {
                    Text(label(.sharedExperienceFormFieldInvalid)).foregroundStyle(Colors.negativeVote)
                }
            }
            if let error = viewModel.experienceFieldError {
                Text(label(error)).font(Typography.subheadline).foregroundStyle(Colors.negativeVote)
            }
        }
        .disabled(viewModel.isLoading)
        .task(id: viewModel.profileState.selectedId) { await viewModel.loadExperienceProfile() }
        .id(viewModel.profileState.activation)
    }

    func label(_ key: UiMessageKey) -> String {
        UiMessages.string(key, locale: nativeUiLocale)
    }

    private var formatPicker: some View {
        let key: UiMessageKey = viewModel
            .followUp == nil ? .sharedExperienceTemplateFormReportFormat : .nativeSwiftPresentationVertical
        return Picker(label(key), selection: $viewModel.experienceTemplateKey) {
            Text(label(.sharedExperienceTemplateFormFreeForm)).tag(ExperienceTemplateKey?.none)
            if let key = viewModel.followUp?.templateKey ?? viewModel.experience.topics.first?.template {
                Text(label(templateLabel(key))).tag(Optional.some(key))
            }
        }
        .pickerStyle(.menu)
        .disabled(viewModel.followUp != nil || viewModel.experience.topics.first?.template == nil)
    }

    private func choice(
        _ key: UiMessageKey,
        placeholder: UiMessageKey,
        options: [String],
        selection: Binding<String>
    ) -> some View {
        Picker(label(key), selection: selection) {
            Text(label(placeholder)).tag("")
            ForEach(options, id: \.self) { value in
                if let name = ExperienceTemplateText.name(value) {
                    Text(UiMessages.string(name, locale: nativeUiLocale)).tag(value)
                }
            }
        }
    }

    private func templateLabel(_ key: ExperienceTemplateKey) -> UiMessageKey {
        switch key {
        case .creditCard: .nativeSwiftPostTypeSpecificFieldsCreditCard
        case .bankAccount: .nativeSwiftPostTypeSpecificFieldsBankAccount
        default: key.titleKey
        }
    }
}
