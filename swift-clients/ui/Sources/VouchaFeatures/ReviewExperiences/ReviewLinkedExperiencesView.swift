import SwiftUI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

extension ReviewLinkedExperience {
    var titleText: UiVerbatimText {
        title.isEmpty ? .message(.extractedPostsReviewLinkedExperiencesUntitled) : .userContent(title)
    }
}

/// The experiences under a review, each with the latest entries of its series.
struct ReviewLinkedExperiencesView: View {
    @Environment(\.locale)
    private var nativeUiLocale
    let experiences: [ReviewLinkedExperience]
    let onNavigate: (String) -> Void

    var body: some View {
        if !experiences.isEmpty {
            VStack(alignment: .leading, spacing: Spacing.sm) {
                Text(UiMessages.string(.extractedPostsReviewLinkedExperiencesTitle, locale: nativeUiLocale))
                    .font(Typography.headline)
                    .accessibilityAddTraits(.isHeader)
                ForEach(rows, id: \.experience.id) { row in
                    Button { onNavigate(row.experience.path) } label: {
                        Text(verbatim: UiMessages.string(row.experience.titleText, locale: nativeUiLocale))
                            .underline()
                            .authoredContentLanguage(
                                declared: nil, detected: row.experience.linguaRsDetectedLanguage
                            )
                    }
                    .buttonStyle(.plain)
                    .accessibilityAddTraits(.isLink)
                    ExperienceSeriesLinks(
                        label: .sharedExperienceSeriesLatest,
                        members: row.series,
                        untitled: .extractedPostsReviewLinkedExperiencesUntitled,
                        onNavigate: onNavigate
                    )
                }
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            .accessibilityElement(children: .contain)
        }
    }

    /// An experience is listed once, whether it is linked or only appears in another's series.
    private var rows: [(experience: ReviewLinkedExperience, series: [ExperienceSeriesMember])] {
        var listed = Set(experiences.map(\.id))
        return experiences.map { experience in
            (experience, (experience.seriesPreview ?? []).filter { listed.insert($0.id).inserted })
        }
    }
}
