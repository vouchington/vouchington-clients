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

    static func rows(_ post: Post, topicNames: [String: String]) -> [Self]? {
        if let key = post.experienceTemplateKey, ExperienceTemplateKey(rawValue: key) == nil { return nil }
        guard let details = post.structuredData else { return [] }
        var rows: [Self] = []
        for (key, value) in details.receivedFields.sorted(by: { $0.0 < $1.0 }) {
            if case .null = value { continue }
            if key == "topic_ids", case let .array(ids) = value {
                for (index, id) in ids.enumerated() {
                    guard case let .string(id) = id, let name = topicNames[id] else { return nil }
                    let label: UiMessageKey = index == 0 ? .sharedExperienceTemplateFormPrimaryTopic :
                        .sharedExperienceTemplateFormAdditionalTopics
                    rows.append(Self(label: label, value: .text(.userContent(name))))
                }
            } else if key == "stated_income_range", case let .object(range) = value {
                guard let bounds = income(range) else { return nil }
                rows.append(contentsOf: bounds)
            } else {
                guard let field = ExperienceField(rawValue: key), let shown = display(field, value) else { return nil }
                rows.append(Self(label: field.label, value: shown))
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

    private static func display(_ field: ExperienceField, _ value: DecodedJSONValue) -> Value? {
        switch value {
        case let .string(raw):
            if field == .outcomeText || field == .bonusRequirements { return .text(.userContent(raw)) }
            if field == .attempt || field == .result, let name = ExperienceTemplateText.name(raw) { return .text(name) }
            if let label = field.options.first(where: { $0.0 == raw })?.1 { return .text(.message(label)) }
            return .text(.protocolValue(raw))
        case let .bool(flag):
            return .text(.message(flag ? .sharedExperienceTemplateFormYes : .sharedExperienceTemplateFormNo))
        case let .number(raw):
            return Int(exactly: raw).map(Value.count)
        default: return money(value).map { .amount($0) }
        }
    }
}
