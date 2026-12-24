import VouchaAPI
import VouchaCore
import VouchaModels

extension NativeCommentThreadViewModel {
    /// Shows the post alone: the server refuses the discussion of an unpublished post.
    func showUnpublished(_ detailResponse: PostEnvelope) {
        apply(detailResponse: detailResponse)
        clearDiscussion()
        threadState = .loaded
        if focusedCommentId != nil {
            ancestorState = .loaded
            focusedState = .loaded
        }
    }

    /// An edit can leave a community post waiting, publish it, or remove it.
    func rereadAfterEdit(client: APIClient, edit: Int) async {
        guard let postId = rootPost?.id else { return }
        let wasUnpublished = communityReviewState != nil
        do {
            let detail: PostEnvelope = try await client.send(.post(idOrSlug: postId))
            guard edit == editSequence else { return }
            if detail.communityReviewState != nil {
                showUnpublished(detail)
            } else if wasUnpublished {
                apply(detailResponse: detail)
                await loadPublishedDiscussion()
            } else {
                rootPost = detail.post.withRenderedHtml(detail.html)
            }
        } catch VouchaError.notFound {
            guard edit == editSequence else { return }
            removeRootPost()
        } catch {
            // The edit is saved and already on screen, so a failed read changes nothing.
        }
    }

    func removeRootPost() {
        rootPost = nil
        communityReviewState = nil
        clearDiscussion()
        threadState = .error(.notFound)
    }

    /// Loaded as further pages, so a failure keeps the post and offers a retry.
    private func loadPublishedDiscussion() async {
        descendantPagination.reset()
        ancestorPagination.reset()
        await loadMoreDescendants()
        if focusedCommentId != nil {
            await loadMoreAncestors()
        }
    }

    private func clearDiscussion() {
        descendantPagination.reset()
        ancestorPagination.reset()
        descendantPosts = []
        ancestorPosts = []
        rebuildCommentTree()
    }
}
