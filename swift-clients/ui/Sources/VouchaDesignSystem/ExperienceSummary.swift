import VouchaLocalization
import VouchaModels

/// The one-line summary of an experience report, with the parts and order of the web's report.
/// A value this build does not know is left out. Callers still apply the body's visibility rules.
public extension Post {
    /// As on the web, a card summarizes only a report that names a template.
    var cardExperienceSummary: UiVerbatimText? {
        experienceTemplateKey == nil ? nil : detailExperienceSummary
    }

    var detailExperienceSummary: UiVerbatimText? {
        guard postType == .experience, deletedAt == nil, placeholderState == nil,
              let details = structuredData else { return nil }
        let template = experienceTemplateKey.flatMap { ExperienceTemplateText.templates[$0] }
        let results = details.attempt.flatMap { template?.attempts[$0] }
        let attempt = results == nil ? nil : ExperienceTemplateText.name(details.attempt)
        let result = details.result.flatMap { results?.contains($0) == true ? ExperienceTemplateText.name($0) : nil }
        let date = details.applicationDate.flatMap {
            UiCalendarDate($0, monthOnly: details.occurredPrecision == "month")
        }
        let parts: [UiVerbatimText?] = [
            template.map { .message($0.title) },
            attempt,
            result ?? details.outcomeText.flatMap { $0.isEmpty ? nil : .userContent($0) },
            date.map { .calendarDate($0) },
            template?.hasCreditScoreRange == true ? details.creditScoreRange.map { .protocolValue($0) } : nil
        ]
        let shown = parts.compactMap { $0 }
        return shown.isEmpty ? nil : .joined(shown)
    }
}
