import Foundation
import VouchaLocalization
import VouchaModels

struct NativePostDraft: Identifiable {
    let id = UUID()
    let row: NativeRouteDestinationRow
    let linkedExperiences: [ReviewLinkedExperience]
}

extension NativePostComposeViewModel {
    func recordDraft() {
        let draft = NativePostDraft(
            row: draftRow,
            linkedExperiences: postType == .review ? reviewExperiences.selected : []
        )
        savedDrafts.insert(draft, at: 0)
    }

    private var draftRow: NativeRouteDestinationRow {
        switch postType {
        case .link:
            .init(
                icon: "link",
                title: title.isEmpty
                    ? .message(.nativeSwiftPostComposeUntitledLink)
                    : .verbatim(title),
                detail: linkURL.trimmedOrNil.map(UiVerbatimText.verbatim)
                    ?? .message(.nativeSwiftPostComposeSavedLinkDraft)
            )
        case .review:
            .init(
                icon: "star",
                title: title.isEmpty
                    ? .message(.nativeSwiftPostComposeUntitledReview)
                    : .verbatim(title),
                detail: .count(reviewTopicRatings.count, item: "rating")
            )
        case .experience:
            .init(
                icon: "chart.bar",
                title: title.isEmpty
                    ? .message(.nativeSwiftPostComposeUntitledDataPoint)
                    : .verbatim(title),
                detail: experienceTemplateKey.map { .message($0.titleKey) }
                    ?? .message(.nativeSwiftPostComposeSavedDataPointDraft)
            )
        default:
            .init(
                icon: "tray.and.arrow.down",
                title: title.isEmpty
                    ? .message(.nativeSwiftPostComposeUntitledDraft)
                    : .verbatim(title),
                detail: bodyText.trimmedOrNil.map(UiVerbatimText.verbatim)
                    ?? imageSummary
                    ?? .message(.nativeSwiftPostComposeSavedDraft)
            )
        }
    }
}
