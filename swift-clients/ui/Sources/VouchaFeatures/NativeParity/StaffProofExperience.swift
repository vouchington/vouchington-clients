import Foundation
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

/// The review panel must show every claim bound by the server before it can enable verification.
struct StaffProofExperience {
    let label: UiMessageKey
    let value: Value

    enum Value {
        case text(UiVerbatimText)
        case amount(Money, edge: UiMessageKey? = nil)
        case count(Int)

        func display(locale: Locale) -> String {
            switch self {
            case let .text(text): UiMessages.string(text, locale: locale)
            case let .amount(money, edge):
                (edge.map { UiMessages.string($0, locale: locale) + " " } ?? "") +
                    DraftMoney.display(money, locale: locale) + " " + money.currency.uppercased()
            case let .count(count): UiMessages.number(count, locale: locale)
            }
        }
    }

    static func rows(_ post: Post) -> [Self]? {
        if let key = post.experienceTemplateKey, ExperienceTemplateKey(rawValue: key) == nil { return nil }
        guard let details = post.structuredData else { return [] }
        var rows: [Self] = []
        for (key, value) in details.receivedFields.sorted(by: { $0.0 < $1.0 }) {
            if case .null = value { continue }
            if key == "topic_ids", case let .array(ids) = value {
                for (index, id) in ids.enumerated() {
                    guard case let .string(id) = id else { return nil }
                    let slug = post.experienceReferralTopics?.first { $0.id == id }?.slug
                    let label: UiMessageKey = index == 0 ? .sharedExperienceTemplateFormPrimaryTopic :
                        .sharedExperienceTemplateFormAdditionalTopics
                    rows.append(Self(label: label, value: .text(.protocolValue(slug ?? id))))
                }
            } else if key == "stated_income_range", case let .object(range) = value {
                guard let bounds = income(range) else { return nil }
                rows.append(contentsOf: bounds)
            } else {
                guard let label = labels[key], let shown = display(key, value) else { return nil }
                rows.append(Self(label: label, value: shown))
            }
        }
        return rows
    }

    private static func income(_ range: DecodedJSONObject) -> [Self]? {
        guard range.allSatisfy({ ["minimum", "maximum"].contains($0.0) }),
              let lower = range["minimum"], let minimum = money(lower) else { return nil }
        let label = UiMessageKey.sharedExperienceTemplateStatedIncomeRange
        let first = Self(label: label, value: .amount(minimum, edge: .sharedExperienceTemplateFormMinimum))
        guard let upper = range["maximum"] else { return [first] }
        if case .null = upper { return [first] }
        guard let maximum = money(upper) else { return nil }
        return [first, Self(label: label, value: .amount(maximum, edge: .sharedExperienceTemplateFormMaximum))]
    }

    private static func money(_ value: DecodedJSONValue) -> Money? {
        guard case let .object(fields) = value, fields.count == 2,
              case let .string(code) = fields["currency"], Currency.minorUnitExponent(for: code) != nil,
              case let .number(raw) = fields["amount"], let amount = Int64(exactly: raw) else { return nil }
        return try? Money(amount: amount, currency: code)
    }

    private static func display(_ key: String, _ value: DecodedJSONValue) -> Value? {
        switch value {
        case let .string(raw):
            if ["outcome_text", "bonus_requirements"].contains(key) { return .text(.userContent(raw)) }
            if let name = ExperienceTemplateText.name(raw) { return .text(name) }
            if let label = options[raw] { return .text(.message(label)) }
            return .text(.protocolValue(raw))
        case let .bool(flag):
            return .text(.message(flag ? .sharedExperienceTemplateFormYes : .sharedExperienceTemplateFormNo))
        case let .number(raw):
            return Int(exactly: raw).map(Value.count)
        default: return money(value).map { .amount($0) }
        }
    }

    private static let labels: [String: UiMessageKey] = [
        "application_date": .sharedExperienceTemplateFormDate,
        "occurred_precision": .sharedExperienceTemplateFormDatePrecision,
        "attempt": .sharedExperienceTemplateFormAttempt,
        "result": .sharedExperienceTemplateFormOutcome,
        "outcome_text": .sharedExperienceTemplateFormOutcomeText,
        "currency": .sharedExperienceTemplateFormCurrency,
        "credit_score_range": .sharedExperienceTemplateCreditScoreRangeLabel,
        "existing_relationship": .sharedExperienceTemplateExistingRelationship,
        "credit_limit": .sharedExperienceTemplateCreditLimit,
        "total_credit_limit_all_cards": .sharedExperienceTemplateTotalCreditLimitAllCards,
        "application_method": .sharedExperienceTemplateApplicationMethodLabel,
        "is_business_application": .sharedExperienceTemplateIsBusinessApplication,
        "hard_inquiries_12m": .sharedExperienceTemplateHardInquiries12m,
        "cards_opened_24m": .sharedExperienceTemplateCardsOpened24m,
        "years_of_credit_history": .sharedExperienceTemplateYearsOfCreditHistory,
        "account_type": .sharedExperienceTemplateAccountTypeLabel,
        "bonus_amount": .sharedExperienceTemplateBonusAmount,
        "minimum_balance_requirement": .sharedExperienceTemplateMinimumBalanceRequirement,
        "direct_deposit_setup": .sharedExperienceTemplateDirectDepositSetup,
        "bonus_requirements": .sharedExperienceTemplateBonusRequirements
    ]

    private static let options: [String: UiMessageKey] = [
        "day": .sharedExperienceTemplateFormDay,
        "month": .sharedExperienceTemplateFormMonth,
        "online": .sharedExperienceTemplateApplicationMethodOnline,
        "phone": .sharedExperienceTemplateApplicationMethodPhone,
        "in_branch": .sharedExperienceTemplateApplicationMethodInBranch,
        "pre_approved": .sharedExperienceTemplateApplicationMethodPreApproved,
        "checking": .sharedExperienceTemplateAccountTypeChecking,
        "savings": .sharedExperienceTemplateAccountTypeSavings,
        "cd": .sharedExperienceTemplateAccountTypeCd,
        "money_market": .sharedExperienceTemplateAccountTypeMoneyMarket
    ]
}
