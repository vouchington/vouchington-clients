import SwiftUI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

/// Title, outcome and date of one Experience, linking to it. It names no author.
struct TopicExperienceRowView: View {
    @Environment(\.locale)
    private var locale
    let row: TopicExperienceRow
    let open: (TopicExperienceRow) -> Void

    var body: some View {
        Button { open(row) } label: {
            VStack(alignment: .leading, spacing: Spacing.xs) {
                Text(UiMessages.string(TopicExperienceText.title(row), locale: locale))
                    .font(Typography.headline)
                    .authoredContentLanguage(declared: row.declaredLanguage, detected: row.detectedLanguage)
                HStack(spacing: Spacing.sm) {
                    Circle().fill(TopicExperienceText.color(row.outcome))
                        .frame(width: 8, height: 8)
                        .accessibilityHidden(true)
                    outcome
                    Text(UiMessages.string(TopicExperienceText.date(row), locale: locale))
                }
                .font(Typography.subheadline)
                .foregroundStyle(Colors.secondaryLabel)
            }
            .frame(maxWidth: .infinity, minHeight: 44, alignment: .leading)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
    }

    @ViewBuilder
    private var outcome: some View {
        if let text = row.outcomeText, !text.isEmpty {
            Text(UiMessages.string(UiVerbatimText.userContent(text), locale: locale))
                .authoredContentLanguage(declared: row.declaredLanguage, detected: row.detectedLanguage)
        } else {
            Text(UiMessages.string(TopicExperienceText.outcome(row.outcome), locale: locale))
        }
    }
}
