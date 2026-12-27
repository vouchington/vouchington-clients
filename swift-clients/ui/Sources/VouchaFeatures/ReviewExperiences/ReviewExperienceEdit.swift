import VouchaModels

/// A picker belongs to one author-only detail read. A later read invalidates its selection.
final class ReviewExperienceEdit {
    let postId: String
    let isAnonymous: Bool
    let saved: [ReviewLinkedExperience]
    let preservedCount: Int

    init?(_ detail: PostEnvelope, viewer: String?) {
        let post = detail.post
        guard let viewer, post.createdById == viewer, post.postType == .review,
              post.canEditContent == true, detail.communityReviewState?.isReadOnly != true,
              let editable = detail.reviewEditableLinkedExperiences else { return nil }
        postId = post.id
        isAnonymous = post.isAnonymous
        saved = editable
        // The server retains archived and opposite-anonymity links without accepting their IDs.
        let otherCount = detail.reviewOtherAnonymityExperiences?.count ?? 0
        preservedCount = max(otherCount, (detail.reviewSavedExperienceLinkCount ?? 0) - editable.count)
    }
}

extension NativeCommentThreadViewModel {
    func applyReviewLinks(_ detail: PostEnvelope) {
        reviewLinkedExperiences = detail.reviewLinkedExperiences ?? []
        reviewEdit = ReviewExperienceEdit(detail, viewer: isSignedIn ? currentUserId : nil)
    }

    func editComposer(for post: Post) -> NativeCommentThreadComposerState {
        var composer = NativeCommentThreadComposerState(kind: .edit(postId: post.id), markdown: post.markdown ?? "")
        composer.editEpoch = threadEpoch
        if let edit = reviewEdit, canEditLinks(edit, postId: post.id) {
            composer.reviewExperiences = ReviewExperiencePickerModel(client: client, userId: currentUserId, edit: edit)
        }
        return composer
    }

    func canEditLinks(_ edit: ReviewExperienceEdit, postId: String) -> Bool {
        sessionIsActive && client?.sessionEpoch == threadEpoch && reviewEdit === edit &&
            edit.postId == postId && rootPost?.id == postId && rootPost?.canEditContent == true &&
            rootPost?.createdById == currentUserId && communityReviewState?.isReadOnly != true
    }
}
