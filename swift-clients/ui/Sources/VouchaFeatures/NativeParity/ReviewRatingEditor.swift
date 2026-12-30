import SwiftUI
import VouchaAPI
import VouchaCore
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

struct ReviewRatingEditor: View {
    @Environment(\.locale)
    private var locale
    private let ratings: [ReviewRating]
    @State
    var model: ReviewRatingEdits

    init?(client: APIClient, post: Post, viewer: String?) {
        guard post.postType == .review, post.canEditContent == true, let viewer, viewer == post.createdById,
              let ratings = post.reviewTopicRatings, !ratings.isEmpty else { return nil }
        self.ratings = ratings
        _model = State(initialValue: ReviewRatingEdits(
            client: client,
            postId: post.id,
            authorId: viewer,
            ratings: ratings
        ))
    }

    var body: some View {
        if !model.inaccessible { controls }
    }

    private var controls: some View {
        VStack(alignment: .leading, spacing: Spacing.md) {
            ForEach(model.original, id: \.topicId) { rating in
                let selected = model.edits[rating.topicId] ?? rating.rating
                Text(verbatim: rating.topic.name).bold()
                if model.conflicts.contains(rating.topicId) {
                    Label(
                        UiMessages.string(.sharedRequestErrorPostWriteConflict, locale: locale),
                        systemImage: "exclamationmark.triangle"
                    )
                    Text(UiMessages.string(
                        .nativeSwiftReviewDisputesRating, parameters: ["rating": String(rating.rating)], locale: locale
                    ))
                }
                HStack {
                    ForEach(1 ... 5, id: \.self) { score in
                        Button { model.select(score, for: rating) } label: {
                            Image(systemName: score <= selected ? "star.fill" : "star")
                                .frame(minWidth: 40, minHeight: 44)
                        }
                        .accessibilityLabel(UiMessages.string(
                            .nativeSwiftReviewDisputesRating, parameters: ["rating": String(score)], locale: locale
                        ))
                        .accessibilityAddTraits(score == selected ? .isSelected : [])
                    }
                }
                .disabled(model.needsRefresh)
            }
            Button(UiMessages.string(
                model.needsRefresh ? .nativeSwiftModerationReportsReviewQueueRefresh : .nativeSwiftCommonSave,
                locale: locale
            )) {
                if model.needsRefresh { model.refresh() } else { model.save() }
            }
            .disabled(!model.needsRefresh && !model.canSave)
            if model.saving {
                ProgressView(UiMessages.string(.nativeTaxonomyDataRequestProcessing, locale: locale))
            } else if let text = model.statusText(locale: locale) { Text(text) }
        }
        .disabled(model.saving)
        .onChange(of: ratings) { _, latest in model.updateFromThread(latest) }
    }
}
