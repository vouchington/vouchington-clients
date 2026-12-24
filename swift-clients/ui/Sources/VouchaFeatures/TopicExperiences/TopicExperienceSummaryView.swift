import SwiftUI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

/// The recent public outcome counts. Nothing shows when there are none.
struct TopicExperienceSummaryView: View {
    @Environment(\.locale)
    private var locale
    let counts: [TopicExperienceSummary.Count]

    var body: some View {
        if !counts.isEmpty {
            VStack(alignment: .leading, spacing: Spacing.sm) {
                Text(UiMessages.string(.sharedTopicExperiencesSummary, locale: locale))
                    .font(Typography.headline)
                    .accessibilityAddTraits(.isHeader)
                ForEach(counts, id: \.outcome) { entry in
                    HStack(spacing: Spacing.sm) {
                        Circle().fill(TopicExperienceText.color(entry.outcome))
                            .frame(width: 8, height: 8)
                            .accessibilityHidden(true)
                        Text(UiMessages.string(TopicExperienceText.outcome(entry.outcome), locale: locale))
                        Text(UiMessages.string(number(entry.count), locale: locale))
                            .fontWeight(.semibold)
                            .monospacedDigit()
                    }
                    .font(Typography.subheadline)
                    .accessibilityElement(children: .combine)
                }
            }
        }
    }

    private func number(_ value: Int) -> UiMessage {
        UiMessage(.nativeSwiftRouteSurfaceNumberValue, numberParameters: ["value": Double(value)])
    }
}
