import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

extension NativeCommentThreadViewModel {
    var deletionMessage: UiMessageKey? {
        switch deletionOutcome {
        case .deleted: .sharedPostDeletionDeleted
        case .removedFromCommunity:
            rootPost?.removedFromCommunity == true && rootPost?.canDelete == true &&
                communityReviewState?.isReadOnly != true ? .sharedPostDeletionRemoved : .sharedPostDeletionWebsite
        case nil: rootPost?.removedFromCommunity == true ? .sharedPostDeletionRemoved : nil
        }
    }

    /// Capture what the user saw when opening the confirmation. A refresh must never promote a
    /// previously confirmed removal to permanent deletion.
    func delete(postId: String, expectedRemoved: Bool = false) async {
        guard let client, sessionIsActive, !deletingPost else { return }
        deletionRefusal = nil
        let epoch = threadEpoch ?? client.sessionEpoch
        let observed = postId == rootPost?.id && rootPost?.removedFromCommunity == true
        guard epoch == client.sessionEpoch, expectedRemoved == observed else {
            deletionRefusal = .message(.nativeSwiftModerationReportsActionFailed)
            mutationState = .error(.api(statusCode: 409, preconditionCode: nil))
            return
        }
        deletingPost = true
        defer { deletingPost = false }
        let deletingRoot = postId == rootPost?.id
        editSequence += 1
        deletionOutcome = nil
        await mutate(operation: {
            let response: PostDeletionResponse = try await client.send(
                .deletePost(postId: postId, expectedRemoved: expectedRemoved),
                expectedSessionEpoch: epoch
            )
            guard sessionIsActive, epoch == client.sessionEpoch else { throw VouchaError.sessionExpired }
            deletionOutcome = response.outcome
        })
        guard sessionIsActive, epoch == client.sessionEpoch else { return }
        if case let .error(error) = mutationState, error.apiStatusCode == 409 {
            if case let .apiMessage(_, _, message) = error, !message.isEmpty {
                deletionRefusal = .userContent(message)
            } else {
                deletionRefusal = .message(.nativeSwiftModerationReportsActionFailed)
            }
            await reloadCurrentThread()
        } else if deletionOutcome == .deleted, deletingRoot {
            removeRootPost(permanentlyDeleted: true)
        } else if deletionOutcome != nil {
            await reloadCurrentThread()
        }
    }
}
