import Foundation
import VouchaAPI
import VouchaModels

struct ExperienceDraft {
    struct Tag: Identifiable, Equatable {
        let id: String
        let name: String
        let type: String
        let template: ExperienceTemplateKey?
    }

    var topics: [Tag] = [] {
        didSet {
            if topics.first != oldValue.first { saveApproval = false }
        }
    }

    var attempt = "" {
        didSet {
            if attempt != oldValue { result = "" }
        }
    }

    var result = "" {
        didSet {
            if result != oldValue { saveApproval = false }
        }
    }

    var outcomeText = ""
    var date = Date()
    var monthOnly = false
    var finances = ExperienceFinances()
    var saveProfile = false
    var saveApproval = false

    var isApprovedApplication: Bool {
        attempt == "apply" && result == "approved" && !topics.isEmpty
    }

    mutating func switchFormat(to template: ExperienceTemplateKey?, profile: ExperienceFinancialProfile?) {
        self = Self(topics: topics, date: date, monthOnly: monthOnly)
        finances.prefill(profile, template: template)
    }

    func data(template: ExperienceTemplateKey?) -> CreatePostJSONValue? {
        let parts = Calendar(identifier: .gregorian).dateComponents([.year, .month, .day], from: date)
        guard let year = parts.year, let month = parts.month, let day = parts.day,
              let occurred = LocalDate(year: year, month: month, day: monthOnly ? 1 : day) else { return nil }
        var fields: [String: CreatePostJSONValue] = [
            "topic_ids": .array(topics.map { .string($0.id) }),
            "application_date": .string(occurred.description),
            "occurred_precision": .string(monthOnly ? "month" : "day")
        ]
        if let template {
            fields["attempt"] = .string(attempt)
            fields["result"] = .string(result)
            if template.takesFinancialFields {
                guard let details = try? finances.values(template: template) else { return nil }
                fields.merge(details) { _, new in new }
            }
        } else {
            fields["outcome_text"] = .string(outcomeText)
        }
        return .experience(fields, template: template)
    }
}
