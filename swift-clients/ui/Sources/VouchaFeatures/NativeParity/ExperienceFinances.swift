import Foundation
import VouchaAPI
import VouchaModels

struct ExperienceFinances {
    var currency = "usd"
    var score = ""
    var minimum = ""
    var maximum = ""
    var creditLimit = ""
    var totalLimit = ""
    var inquiries = ""
    var opened = ""
    var years = ""
    var relationship: Bool?
    var business: Bool?
    var method = ""
    var accountType = ""
    var bonus = ""
    var requirements = ""
    var balance = ""
    var deposit: Bool?
    private let locale = Locale.current

    mutating func prefill(_ profile: ExperienceFinancialProfile?, template: ExperienceTemplateKey?) {
        guard let profile, template?.takesFinancialFields == true else { return }
        if [minimum, maximum, totalLimit, creditLimit, bonus, balance].allSatisfy(\.isEmpty) {
            currency = profile.currency
        }
        if score.isEmpty { score = profile.creditScoreRange ?? "" }
        if currency == profile.currency, minimum.isEmpty, maximum.isEmpty, let range = profile.statedIncomeRange {
            minimum = DraftMoney.display(range.minimum, locale: locale)
            maximum = range.maximum.map { DraftMoney.display($0, locale: locale) } ?? ""
        }
        guard template == .creditCard else { return }
        if inquiries.isEmpty { inquiries = profile.hardInquiries12m.map(String.init) ?? "" }
        if opened.isEmpty { opened = profile.cardsOpened24m.map(String.init) ?? "" }
        if years.isEmpty { years = profile.yearsOfCreditHistory.map(String.init) ?? "" }
        if currency == profile.currency, totalLimit.isEmpty, let amount = profile.totalCreditLimit {
            totalLimit = DraftMoney.display(amount, locale: locale)
        }
    }

    mutating func changeCurrency(_ code: String) {
        guard code != currency else { return }
        currency = code
        minimum = ""
        maximum = ""
        totalLimit = ""
        creditLimit = ""
        bonus = ""
        balance = ""
    }

    func values(template: ExperienceTemplateKey) throws -> [String: CreatePostJSONValue] {
        var fields: [String: CreatePostJSONValue] = ["currency": .string(currency)]
        fields["credit_score_range"] = score.trimmedOrNil.map(CreatePostJSONValue.string)
        fields["existing_relationship"] = relationship.map(CreatePostJSONValue.bool)
        let upper = try amount(maximum)
        if let lower = try amount(minimum) {
            let range = try MoneyRange(minimum: lower, maximum: upper)
            fields["stated_income_range"] = .object([
                "minimum": range.minimum.jsonAmount, "maximum": range.maximum?.jsonAmount ?? .null
            ])
        } else if upper != nil {
            throw MoneyValidationError.invalidRange
        }
        if template == .creditCard {
            fields["credit_limit"] = try amount(creditLimit)?.jsonAmount
            fields["total_credit_limit_all_cards"] = try amount(totalLimit)?.jsonAmount
            fields["is_business_application"] = business.map(CreatePostJSONValue.bool)
            fields["application_method"] = method.trimmedOrNil.map(CreatePostJSONValue.string)
            for (key, raw) in [
                ("hard_inquiries_12m", inquiries), ("cards_opened_24m", opened), ("years_of_credit_history", years)
            ] where !raw.isEmpty {
                guard let count = Int(raw),
                      (0 ... 100).contains(count) else { throw MoneyValidationError.invalidAmount }
                fields[key] = .integer(count)
            }
        } else {
            fields["bonus_amount"] = try amount(bonus)?.jsonAmount
            fields["minimum_balance_requirement"] = try amount(balance)?.jsonAmount
            fields["direct_deposit_setup"] = deposit.map(CreatePostJSONValue.bool)
            fields["account_type"] = accountType.trimmedOrNil.map(CreatePostJSONValue.string)
            guard requirements.unicodeScalars.count <= 500 else { throw MoneyValidationError.invalidAmount }
            fields["bonus_requirements"] = requirements.trimmedOrNil.map(CreatePostJSONValue.string)
        }
        return fields
    }

    func profileChanges(
        template: ExperienceTemplateKey, previous: ExperienceFinancialProfile?
    ) throws -> [String: CreatePostJSONValue] {
        let values = try values(template: template)
        var changes: [String: CreatePostJSONValue] = ["currency": .string(currency)]
        let changed = previous.map { $0.currency != currency } ?? false
        func copy(_ key: String, from source: String? = nil, clear: Bool) {
            if let value = values[source ?? key] {
                changes[key] = value
            } else if clear {
                changes[key] = .null
            }
        }
        copy("credit_score_range", clear: previous?.creditScoreRange != nil)
        copy("stated_income_range", clear: changed || previous?.statedIncomeRange != nil)
        if template == .creditCard {
            copy(
                "total_credit_limit",
                from: "total_credit_limit_all_cards",
                clear: changed || previous?.totalCreditLimit != nil
            )
            copy("hard_inquiries_12m", clear: previous?.hardInquiries12m != nil)
            copy("cards_opened_24m", clear: previous?.cardsOpened24m != nil)
            copy("years_of_credit_history", clear: previous?.yearsOfCreditHistory != nil)
        } else if changed {
            changes["total_credit_limit"] = .null
        }
        return changes
    }

    private func amount(_ text: String) throws -> Money? {
        try DraftMoney.parse(text, currency: currency, locale: locale)
    }
}

private extension Money {
    var jsonAmount: CreatePostJSONValue {
        .object(["currency": .string(currency), "amount": .integer(Int(amount))])
    }
}
