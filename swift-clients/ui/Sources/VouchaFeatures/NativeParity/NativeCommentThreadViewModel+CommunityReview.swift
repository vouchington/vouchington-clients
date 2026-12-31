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

    /// A load that started during the save, or is still running, may hold the post from before it,
    /// so the thread is loaded again. Otherwise only the post is read.
    func refreshAfterEdit(client: APIClient, edit: Int, loads: Int) async {
        guard sessionIsActive, client.sessionEpoch == threadEpoch, edit == editSequence else { return }
        if case .loading = threadState {
            await reloadCurrentThread()
        } else if loads != loadSequence {
            await reloadCurrentThread()
        } else {
            await rereadAfterEdit(client: client, edit: edit)
        }
    }

    /// An edit can leave a community post waiting, publish it, or remove it.
    private func rereadAfterEdit(client: APIClient, edit: Int) async {
        let loads = loadSequence
        guard let postId = rootPost?.id, let threadEpoch else { return }
        let proofAtRead = proofRevision
        let wasUnpublished = communityReviewState != nil
        do {
            let detail: PostEnvelope = try await client.send(.post(idOrSlug: postId), expectedSessionEpoch: threadEpoch)
            guard sessionIsActive, client.sessionEpoch == threadEpoch, edit == editSequence,
                  loads == loadSequence else { return }
            let latestVerification = rootPost?.proofVerified
            if detail.communityReviewState != nil {
                showUnpublished(detail)
            } else if wasUnpublished {
                apply(detailResponse: detail)
            } else {
                rootPost = detail.post.withRenderedHtml(detail.html)
                applyReviewLinks(detail)
            }
            if proofAtRead != proofRevision, rootPost?.id == postId {
                rootPost?.proofVerified = latestVerification
            }
            if wasUnpublished, detail.communityReviewState == nil {
                await loadPublishedDiscussion()
            }
        } catch VouchaError.notFound {
            guard sessionIsActive, client.sessionEpoch == threadEpoch, edit == editSequence,
                  loads == loadSequence else { return }
            removeRootPost()
        } catch {
            // The edit is saved and already on screen, so a failed read changes nothing.
        }
    }

    func removeRootPost(permanentlyDeleted: Bool = false) {
        didDeleteRoot = permanentlyDeleted
        if !permanentlyDeleted { deletionOutcome = nil }
        rootPost = nil
        reviewEdit = nil
        reviewLinkedExperiences = []
        communityReviewState = nil
        communityRejectionReason = nil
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
