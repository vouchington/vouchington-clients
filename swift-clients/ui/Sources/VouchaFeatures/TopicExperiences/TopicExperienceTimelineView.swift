import SwiftUI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

/// One dot per loaded Experience, placed by date, with undated ones and the outcome colors below.
struct TopicExperienceTimelineView: View {
    @Environment(\.locale)
    private var locale
    let timeline: TopicExperienceTimeline
    let open: (TopicExperienceRow) -> Void

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.sm) {
            Text(UiMessages.string(.sharedTopicExperiencesTimeline, locale: locale))
                .font(Typography.headline)
                .accessibilityAddTraits(.isHeader)
            if !timeline.points.isEmpty {
                plot
                HStack {
                    if let earliest = timeline.earliest { caption(TopicExperienceText.date(earliest)) }
                    Spacer()
                    if let latest = timeline.latest { caption(TopicExperienceText.date(latest)) }
                }
            }
            if !timeline.undated.isEmpty {
                caption(.message(.sharedTopicExperiencesNoDate))
                LazyVGrid(columns: [GridItem(.adaptive(minimum: 28), spacing: 0)], alignment: .leading) {
                    ForEach(timeline.undated) { dot($0) }
                }
            }
            LazyVGrid(columns: [GridItem(.adaptive(minimum: 140))], alignment: .leading) {
                ForEach(timeline.outcomes, id: \.self) { outcome in
                    HStack(spacing: Spacing.sm) {
                        Circle().fill(TopicExperienceText.color(outcome))
                            .frame(width: 8, height: 8)
                            .accessibilityHidden(true)
                        caption(.message(TopicExperienceText.outcome(outcome)))
                    }
                }
            }
        }
    }

    private var plot: some View {
        let height = CGFloat(timeline.laneCount) * 28 + 4
        return ScrollView {
            GeometryReader { geometry in
                ZStack(alignment: .topLeading) {
                    ForEach(timeline.points) { point in
                        dot(point.row)
                            .offset(
                                x: geometry.size.width * point.position / 100 - 14,
                                y: CGFloat(point.lane) * 28
                            )
                    }
                }
            }
            .frame(height: height)
        }
        .frame(height: min(height, 224))
    }

    private func dot(_ row: TopicExperienceRow) -> some View {
        let name = UiMessages.string(TopicExperienceText.dotName(row), locale: locale)
        return Button { open(row) } label: {
            Circle().fill(TopicExperienceText.color(row.outcome))
                .frame(width: 12, height: 12)
                .frame(width: 28, height: 28)
                .contentShape(Circle())
        }
        .buttonStyle(.plain)
        .accessibilityLabel(name)
        .help(name)
    }

    private func caption(_ text: UiVerbatimText) -> some View {
        Text(UiMessages.string(text, locale: locale))
            .font(Typography.caption)
            .foregroundStyle(Colors.secondaryLabel)
    }
}
