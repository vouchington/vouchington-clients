import SwiftUI
import VouchaLocalization
import VouchaModels

/// The web's labels, colors and date texts for a topic's Experiences.
enum TopicExperienceText {
    static func outcome(_ value: String?) -> UiMessageKey {
        value.flatMap { outcomes[$0]?.label } ?? .sharedTopicExperiencesFreeForm
    }

    static func color(_ value: String?) -> Color {
        value.flatMap { outcomes[$0]?.color } ?? .gray
    }

    static func title(_ row: TopicExperienceRow) -> UiVerbatimText {
        guard let title = row.title, !title.isEmpty else { return .message(.sharedTopicExperiencesUntitled) }
        return .userContent(title)
    }

    static func date(_ row: TopicExperienceRow) -> UiVerbatimText {
        row.occurredOn.flatMap { UiCalendarDate($0, monthOnly: row.monthOnly) }.map { .calendarDate($0) }
            ?? .message(.sharedTopicExperiencesNoDate)
    }

    /// Title, outcome and date, which names a timeline dot.
    static func dotName(_ row: TopicExperienceRow) -> UiVerbatimText {
        .joined([title(row), .message(outcome(row.outcome)), date(row)])
    }

    private static let outcomes: [String: (label: UiMessageKey, color: Color)] = [
        "approved": (.sharedExperienceTemplateApproved, .green),
        "denied": (.sharedExperienceTemplateDenied, .red),
        "pending": (.sharedExperienceTemplatePending, .yellow),
        "counter_offer": (.sharedExperienceTemplateCounterOffer, .orange),
        "retention_offer": (.sharedExperienceTemplateRetentionOffer, .indigo),
        "sign_up_bonus": (.sharedExperienceTemplateSignUpBonus, .purple),
        "offer": (.sharedExperienceTemplateOffer, .blue),
        "waitlisted": (.sharedExperienceTemplateWaitlisted, .pink),
        "completed": (.sharedExperienceTemplateCompleted, .teal)
    ]
}
