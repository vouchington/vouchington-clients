import Foundation

public extension ExperienceTemplateKey {
    /// The templates of the web's `ts-shared/experiences`: the results each attempt allows.
    var attempts: [String: Set<String>] {
        let application: Set = ["approved", "denied", "pending"]
        let offer: Set = ["offer", "denied", "pending"]
        return switch self {
        case .creditCard:
            [
                "apply": application.union(["counter_offer"]),
                "credit_limit_increase": application,
                "retention_call": offer.union(["retention_offer"]),
                "sign_up_bonus": offer.union(["sign_up_bonus"])
            ]
        case .bankAccount: ["apply": application, "sign_up_bonus": offer.union(["sign_up_bonus"])]
        case .airlineLoyalty: ["join": application, "redeem": application, "status_match": application]
        case .university: ["apply": application.union(["waitlisted"]), "financial_aid": application]
        case .employer: ["apply": application.union(["offer"]), "promotion": application]
        case .citizenshipVisa: ["apply": application, "renew": application]
        case .propertyManagement:
            ["apply": application, "maintenance": ["completed", "denied", "pending"], "renew": application]
        }
    }

    /// Only the financial templates take a credit score and the other profile fields.
    var takesFinancialFields: Bool {
        self == .creditCard || self == .bankAccount
    }
}

/// What the server's submission schema requires. A nil template is a free-form experience.
public enum ExperienceSubmission {
    public static func accepts(_ json: String, template: ExperienceTemplateKey?) -> Bool {
        guard let fields = try? JSONSerialization.jsonObject(with: Data(json.utf8)) as? [String: Any],
              fields["schema_version"] == nil, fields["vertical"] == nil,
              let ids = fields["topic_ids"] as? [String], (1 ... 5).contains(ids.count),
              Set(ids.compactMap(UUID.init(uuidString:))).count == ids.count,
              hasValidDate(fields) else { return false }
        let shared: Set = ["topic_ids", "application_date", "occurred_precision"]
        guard let template else {
            return Set(fields.keys).isSubset(of: shared.union(["outcome_text"]))
                && isOutcomeText(fields["outcome_text"])
        }
        if !template.takesFinancialFields,
           !Set(fields.keys).isSubset(of: shared.union(["attempt", "result", "currency"])) {
            return false
        }
        if let currency = fields["currency"] {
            guard let code = currency as? String, Currency.supported.contains(where: { $0.code == code }) else {
                return false
            }
        }
        if let score = fields["credit_score_range"] {
            guard let value = score as? String,
                  ["300-579", "580-669", "670-739", "740-799", "800-850"].contains(value) else { return false }
        }
        guard let attempt = fields["attempt"] as? String,
              let result = fields["result"] as? String else { return false }
        return template.attempts[attempt]?.contains(result) == true
    }

    private static func hasValidDate(_ fields: [String: Any]) -> Bool {
        guard let date = fields["application_date"] as? String,
              let day = try? Date.ISO8601FormatStyle().year().month().day().parse(date),
              day.formatted(.iso8601.year().month().day()) == date else { return false }
        guard let precision = fields["occurred_precision"] else { return true }
        guard let value = precision as? String else { return false }
        return value == "day" || (value == "month" && date.hasSuffix("-01"))
    }

    /// The server counts code points and refuses a blank line.
    private static func isOutcomeText(_ value: Any?) -> Bool {
        guard let text = value as? String else { return false }
        return !text.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty && text.unicodeScalars.count <= 140
    }
}
