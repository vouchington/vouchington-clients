import Foundation

public extension ExperienceTemplateKey {
    func acceptsSubmission(_ json: String) -> Bool {
        guard let fields = try? JSONSerialization.jsonObject(with: Data(json.utf8)) as? [String: Any],
              fields["schema_version"] == nil, fields["vertical"] == nil,
              let ids = fields["topic_ids"] as? [String], (1 ... 5).contains(ids.count),
              Set(ids.compactMap(UUID.init(uuidString:))).count == ids.count,
              let date = fields["application_date"] as? String,
              let day = try? Date.ISO8601FormatStyle().year().month().day().parse(date),
              day.formatted(.iso8601.year().month().day()) == date,
              let attempt = fields["attempt"] as? String,
              let result = fields["result"] as? String else { return false }
        if let precision = fields["occurred_precision"] {
            guard let value = precision as? String,
                  value == "day" || (value == "month" && date.hasSuffix("-01")) else { return false }
        }
        if let score = fields["credit_score_range"] {
            guard let value = score as? String,
                  ["300-579", "580-669", "670-739", "740-799", "800-850"].contains(value) else { return false }
        }
        switch (self, attempt) {
        case (_, "apply"):
            return ["approved", "pending", "denied"]
                .contains(result) || (self == .creditCard && result == "counter_offer")
        case (.creditCard, "credit_limit_increase"):
            return ["approved", "pending", "denied"].contains(result)
        case (.creditCard, "retention_call"):
            return ["offer", "pending", "denied", "retention_offer"].contains(result)
        case (_, "sign_up_bonus"):
            return ["offer", "pending", "denied", "sign_up_bonus"].contains(result)
        default: return false
        }
    }
}
