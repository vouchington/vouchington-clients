import SwiftUI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

struct ExperienceFinanceFields: View {
    @Environment(\.locale)
    private var locale
    @Binding var values: ExperienceFinances
    let template: ExperienceTemplateKey

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.sm) {
            Picker(label(ExperienceField.currency.label), selection: Binding(
                get: { values.currency }, set: { values.changeCurrency($0) }
            )) {
                ForEach(Currency.supported) { currency in
                    Text(verbatim: currency.code.uppercased()).tag(currency.code)
                }
            }
            .disabled(hasAmounts)
            if hasAmounts { Text(label(.sharedExperienceTemplateFormClearAmountToChangeCurrency)) }
            choice(.creditScoreRange, $values.score)
            Text(label(.sharedExperienceTemplateStatedIncomeRange))
            field(.sharedExperienceTemplateFormMinimum, $values.minimum)
            field(.sharedExperienceTemplateFormMaximum, $values.maximum)
            yesNo(ExperienceField.existingRelationship.label, $values.relationship)
            if template == .creditCard {
                card
            } else {
                bank
            }
            if (try? values.values(template: template)) == nil {
                Text(label(.sharedExperienceFormFieldInvalid)).foregroundStyle(Colors.negativeVote)
            }
        }
    }

    private var hasAmounts: Bool {
        [values.minimum, values.maximum, values.totalLimit, values.creditLimit, values.bonus, values.balance]
            .contains { !$0.isEmpty }
    }

    @ViewBuilder
    private var card: some View {
        choice(.applicationMethod, $values.method)
        yesNo(ExperienceField.isBusinessApplication.label, $values.business)
        field(ExperienceField.hardInquiries12M.label, $values.inquiries)
        field(ExperienceField.cardsOpened24M.label, $values.opened)
        field(ExperienceField.yearsOfCreditHistory.label, $values.years)
        field(ExperienceField.totalCreditLimitAllCards.label, $values.totalLimit)
        field(ExperienceField.creditLimit.label, $values.creditLimit)
    }

    @ViewBuilder
    private var bank: some View {
        choice(.accountType, $values.accountType)
        field(ExperienceField.bonusAmount.label, $values.bonus)
        field(ExperienceField.minimumBalanceRequirement.label, $values.balance)
        yesNo(ExperienceField.directDepositSetup.label, $values.deposit)
        field(ExperienceField.bonusRequirements.label, $values.requirements)
    }

    private func field(_ key: UiMessageKey, _ value: Binding<String>) -> some View {
        LabeledContent(label(key)) { TextField(label(key), text: value).labelsHidden() }
    }

    private func choice(
        _ field: ExperienceField,
        _ value: Binding<String>
    ) -> some View {
        Picker(label(field.label), selection: value) {
            Text(label(.sharedExperienceTemplateFormNotSpecified)).tag("")
            ForEach(field.options, id: \.0) { option in
                Text(label(option.1)).tag(option.0)
            }
        }
    }

    private func yesNo(_ key: UiMessageKey, _ value: Binding<Bool?>) -> some View {
        Picker(label(key), selection: value) {
            Text(label(.sharedExperienceTemplateFormNotSpecified)).tag(Bool?.none)
            Text(label(.sharedExperienceTemplateFormYes)).tag(Optional.some(true))
            Text(label(.sharedExperienceTemplateFormNo)).tag(Optional.some(false))
        }
    }

    private func label(_ key: UiMessageKey) -> String {
        UiMessages.string(key, locale: locale)
    }
}
