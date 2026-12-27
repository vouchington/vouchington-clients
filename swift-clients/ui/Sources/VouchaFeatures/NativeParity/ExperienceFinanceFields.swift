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
            Picker(label(.sharedExperienceTemplateFormCurrency), selection: Binding(
                get: { values.currency }, set: { values.changeCurrency($0) }
            )) {
                ForEach(Currency.supported) { currency in
                    Text(verbatim: currency.code.uppercased()).tag(currency.code)
                }
            }
            .disabled(hasAmounts)
            if hasAmounts { Text(label(.sharedExperienceTemplateFormClearAmountToChangeCurrency)) }
            choice(.sharedExperienceTemplateCreditScoreRangeLabel, $values.score, [
                ("300-579", .sharedExperienceTemplateCreditScoreRangeRange300579),
                ("580-669", .sharedExperienceTemplateCreditScoreRangeRange580669),
                ("670-739", .sharedExperienceTemplateCreditScoreRangeRange670739),
                ("740-799", .sharedExperienceTemplateCreditScoreRangeRange740799),
                ("800-850", .sharedExperienceTemplateCreditScoreRangeRange800850)
            ])
            Text(label(.sharedExperienceTemplateStatedIncomeRange))
            field(.sharedExperienceTemplateFormMinimum, $values.minimum)
            field(.sharedExperienceTemplateFormMaximum, $values.maximum)
            yesNo(.sharedExperienceTemplateExistingRelationship, $values.relationship)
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
        choice(.sharedExperienceTemplateApplicationMethodLabel, $values.method, [
            ("online", .sharedExperienceTemplateApplicationMethodOnline),
            ("phone", .sharedExperienceTemplateApplicationMethodPhone),
            ("in_branch", .sharedExperienceTemplateApplicationMethodInBranch),
            ("pre_approved", .sharedExperienceTemplateApplicationMethodPreApproved)
        ])
        yesNo(.sharedExperienceTemplateIsBusinessApplication, $values.business)
        field(.sharedExperienceTemplateHardInquiries12m, $values.inquiries)
        field(.sharedExperienceTemplateCardsOpened24m, $values.opened)
        field(.sharedExperienceTemplateYearsOfCreditHistory, $values.years)
        field(.sharedExperienceTemplateTotalCreditLimitAllCards, $values.totalLimit)
        field(.sharedExperienceTemplateCreditLimit, $values.creditLimit)
    }

    @ViewBuilder
    private var bank: some View {
        choice(.sharedExperienceTemplateAccountTypeLabel, $values.accountType, [
            ("checking", .sharedExperienceTemplateAccountTypeChecking),
            ("savings", .sharedExperienceTemplateAccountTypeSavings),
            ("cd", .sharedExperienceTemplateAccountTypeCd),
            ("money_market", .sharedExperienceTemplateAccountTypeMoneyMarket)
        ])
        field(.sharedExperienceTemplateBonusAmount, $values.bonus)
        field(.sharedExperienceTemplateMinimumBalanceRequirement, $values.balance)
        yesNo(.sharedExperienceTemplateDirectDepositSetup, $values.deposit)
        field(.sharedExperienceTemplateBonusRequirements, $values.requirements)
    }

    private func field(_ key: UiMessageKey, _ value: Binding<String>) -> some View {
        LabeledContent(label(key)) { TextField(label(key), text: value).labelsHidden() }
    }

    private func choice(
        _ key: UiMessageKey,
        _ value: Binding<String>,
        _ options: [(String, UiMessageKey)]
    ) -> some View {
        Picker(label(key), selection: value) {
            Text(label(.sharedExperienceTemplateFormNotSpecified)).tag("")
            ForEach(options, id: \.0) { option in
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
