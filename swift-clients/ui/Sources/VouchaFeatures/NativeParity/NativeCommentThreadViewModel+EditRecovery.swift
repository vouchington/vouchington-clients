import VouchaAPI
import VouchaCore
import VouchaModels

extension NativeCommentThreadViewModel {
    var editorRequiresRefresh: Bool {
        if case .loading = mutationState { return false }
        if client?.sessionEpoch != threadEpoch { return true }
        return switch mutationState {
        case .error(.sessionExpired), .error(.notFound): true
        default: false
        }
    }

    /// A failed sign-out can advance the session epoch without changing the signed-in identity.
    /// Recheck the viewer and permissions before offering another Save. Never replay a PATCH.
    func refreshEditor(_ draft: NativeCommentThreadComposerState) async -> NativeCommentThreadComposerState? {
        guard case let .edit(postId) = draft.kind, sessionIsActive, isSignedIn,
              let client, let currentUserId, editorRequiresRefresh else { return nil }
        let epoch = client.sessionEpoch
        let loads = loadSequence
        let edits = editSequence
        mutationState = .loading
        do {
            let viewer: SettingsIdentityResponse = try await client.send(.myIdentity, expectedSessionEpoch: epoch)
            guard sessionIsActive, viewer.identity.id == currentUserId else { throw VouchaError.sessionExpired }
            let detail: PostEnvelope = try await client.send(.post(idOrSlug: postId), expectedSessionEpoch: epoch)
            guard sessionIsActive, client.sessionEpoch == epoch, loads == loadSequence, edits == editSequence,
                  detail.post.id == postId, detail.post.canEditContent == true,
                  detail.communityReviewState?.isReadOnly != true else { throw VouchaError.sessionExpired }
            if postId == rootPost?.id {
                rootPost = detail.post.withRenderedHtml(detail.html)
                applyReviewLinks(detail)
            }
            threadEpoch = epoch
            var refreshed = editComposer(for: detail.post)
            refreshed.markdown = draft.markdown
            mutationState = .idle
            return refreshed
        } catch {
            if sessionIsActive, edits == editSequence { mutationState = .error(.sessionExpired) }
            return nil
        }
    }
}
