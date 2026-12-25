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
            Picker(
                UiMessages.string(.nativeSwiftPresentationVertical, locale: nativeUiLocale),
                selection: $viewModel.experienceTemplateKey
            ) {
                Text(UiMessages.string(.sharedTopicExperiencesFreeForm, locale: nativeUiLocale))
                    .tag(ExperienceTemplateKey?.none)
                ForEach(ExperienceTemplateKey.allCases, id: \.self) { key in
                    Text(UiMessages.string(label(key), locale: nativeUiLocale))
                        .tag(Optional.some(key))
                }
            }
            .pickerStyle(.menu)
            .disabled(viewModel.followUp != nil)

            TextEditor(text: $viewModel.experienceStructuredDataJSON)
                .frame(minHeight: 96)
                .overlay(
                    RoundedRectangle(cornerRadius: 8, style: .continuous)
                        .strokeBorder(.quaternary, lineWidth: 1)
                )

            if let error = viewModel.experienceFieldError {
                Text(UiMessages.string(error, locale: nativeUiLocale))
                    .font(Typography.subheadline)
                    .foregroundStyle(Colors.negativeVote)
            }
        }
    }

    private func label(_ key: ExperienceTemplateKey) -> UiMessageKey {
        switch key {
        case .creditCard: .nativeSwiftPostTypeSpecificFieldsCreditCard
        case .bankAccount: .nativeSwiftPostTypeSpecificFieldsBankAccount
        default: key.titleKey
        }
    }
}
