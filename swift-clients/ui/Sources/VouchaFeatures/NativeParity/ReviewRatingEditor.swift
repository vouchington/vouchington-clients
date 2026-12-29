import SwiftUI
import VouchaAPI
import VouchaCore
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

@MainActor
@Observable
final class ReviewRatingEdits {
    let client: APIClient
    let postId: String
    let epoch: UInt64
    var original: [ReviewRating]
    var edits: [String: Int] = [:]
    private(set) var saveTask: Task<Void, Never>?
    var saving: Bool {
        saveTask != nil
    }

    var message: UiMessageKey?

    init(client: APIClient, postId: String, ratings: [ReviewRating]) {
        self.client = client
        self.postId = postId
        epoch = client.sessionEpoch
        original = ratings
    }

    func select(_ score: Int, for rating: ReviewRating) {
        guard !saving, (1 ... 5).contains(score) else { return }
        message = nil
        edits[rating.topicId] = score == rating.rating ? nil : score
    }

    func save() {
        guard !saving, !edits.isEmpty, epoch == client.sessionEpoch else { return }
        saveTask = Task { await submit() }
    }

    private func submit() async {
        defer { saveTask = nil }
        guard epoch == client.sessionEpoch else { return }
        do {
            let _: EmptyResponse = try await client.send(
                .replaceReviewRatings(postId: postId, original: original, edits: edits)
            )
            guard client.sessionEpoch == epoch else { return }
            for index in original.indices {
                if let score = edits[original[index].topicId] { original[index].rating = score }
            }
            edits.removeAll()
            message = .nativeSwiftCommonSaved
        } catch {
            guard client.sessionEpoch == epoch else { return }
            switch error {
            case VouchaError.api(409, _), VouchaError.apiMessage(409, _, _):
                message = .sharedRequestErrorPostWriteConflict
            default:
                message = .nativeCommonSomethingWentWrong
            }
        }
    }
}

struct ReviewRatingEditor: View {
    @Environment(\.locale)
    private var locale
    @State
    var model: ReviewRatingEdits

    init?(client: APIClient, post: Post, viewer: String?) {
        guard post.postType == .review, post.canEditContent == true, let viewer, viewer == post.createdById,
              let ratings = post.reviewTopicRatings, !ratings.isEmpty else { return nil }
        _model = State(initialValue: ReviewRatingEdits(client: client, postId: post.id, ratings: ratings))
    }

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.md) {
            ForEach(model.original, id: \.topicId) { rating in
                let selected = model.edits[rating.topicId] ?? rating.rating
                Text(verbatim: rating.topic.name).bold()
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
            }
            Button(UiMessages.string(.nativeSwiftCommonSave, locale: locale)) {
                model.save()
            }
            .disabled(model.edits.isEmpty)
            if let message = model.message { Text(UiMessages.string(message, locale: locale)) }
        }
        .disabled(model.saving)
    }
}
