import Foundation
import VouchaAPI
import VouchaCore
import VouchaModels

public extension NativeCommentThreadViewModel {
    func toggleSave(postId: String) async {
        guard let client else { return }
        let isSaved = bookmarksByPostId[postId]?["save"] ?? false
        await mutate(operation: {
            if isSaved {
                let _: EmptyResponse = try await client.send(.unbookmark(
                    entityType: "post",
                    entityId: postId,
                    predicate: "save"
                ))
            } else {
                let _: EmptyResponse = try await client.send(.bookmark(
                    entityType: "post",
                    entityId: postId,
                    predicate: "save"
                ))
            }
            setBookmark(postId: postId, predicate: "save", active: !isSaved)
        })
    }

    func report(postId: String, reason: String, note: String?, turnstileToken: String? = nil) async {
        guard let client else { return }
        await mutate(operation: {
            let _: EmptyResponse = try await client.send(.report(
                entityType: "post",
                entityId: postId,
                reason: reason,
                note: note,
                turnstileToken: turnstileToken
            ))
        })
    }

    @discardableResult
    internal func edit(
        postId: String, markdown: String, reviewExperiences picker: ReviewExperiencePickerModel? = nil,
        expectedEpoch: UInt64? = nil
    ) async -> Bool {
        guard let client, let threadEpoch, sessionIsActive, threadEpoch == client.sessionEpoch,
              expectedEpoch == nil || expectedEpoch == threadEpoch else {
            mutationState = .error(.sessionExpired)
            return false
        }
        if let picker {
            if case .loading = mutationState { return false }
            guard let context = picker.edit, canEditLinks(context, postId: postId) else {
                mutationState = .error(.notFound)
                return false
            }
        }
        let ids = picker?.submittedIds
        let proofAtWrite = proofRevision
        var saved = false
        editSequence += 1
        let edit = editSequence
        let loads = loadSequence
        await mutate(operation: {
            let response: CommentThreadPostMutationResponse = try await client.send(.updatePost(
                postId: postId,
                body: UpdatePostBody(markdown: markdown, reviewExperienceIds: ids)
            ), expectedSessionEpoch: threadEpoch)
            guard sessionIsActive, threadEpoch == client.sessionEpoch, edit == editSequence else { return }
            let post = await renderedMutationPost(response.post, client: client)
            guard sessionIsActive, threadEpoch == client.sessionEpoch, edit == editSequence else { return }
            saved = true
            applyEditedPost(post, proofAtWrite: proofAtWrite)
            if ids != nil {
                // Only a fresh detail read can supply reader-visible links and their series previews.
                reviewLinkedExperiences = []
                reviewEdit = nil
            }
        })
        if sessionIsActive, threadEpoch != client.sessionEpoch { mutationState = .error(.sessionExpired) }
        guard saved else { return false }
        if postId == rootPost?.id, rootPost?.communityId != nil || ids != nil {
            await refreshAfterEdit(client: client, edit: edit, loads: loads)
        }
        return true
    }

    private func applyEditedPost(_ post: Post, proofAtWrite: Int) {
        var edited = post
        if proofAtWrite != proofRevision, post.id == rootPost?.id {
            edited.proofVerified = rootPost?.proofVerified
        }
        apply(mutationPost: edited)
    }

    func toggleLock(postId: String, lockedAt: Date?) async {
        guard let client else { return }
        await mutate(reload: true, operation: {
            if lockedAt == nil {
                let _: EmptyResponse = try await client.send(.lockPost(postId: postId))
            } else {
                let _: EmptyResponse = try await client.send(.unlockPost(postId: postId))
            }
        })
    }

    func reply(
        parentId: String,
        markdown: String,
        draftId: UUID? = nil,
        isAnonymous: Bool = false,
        turnstileToken: String? = nil
    ) async {
        guard let client else { return }
        let trimmed = markdown.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return }
        let canonicalIntent = [rootPostId, parentId, trimmed, isAnonymous ? "1" : "0"].joined(separator: "\u{001F}")
        let commentScope = "comment\u{001F}\(parentId)"
        let idempotencyKey = await contributionIdentity.key(surface: commentScope, canonicalIntent: canonicalIntent)
        await mutate(replyDraft: draftId, operation: {
            let response: CommentThreadPostMutationResponse = try await client.send(.createPost(
                postType: .comment,
                title: "",
                markdown: trimmed,
                isAnonymous: isAnonymous,
                rootId: rootPostId,
                parentId: parentId,
                turnstileToken: turnstileToken,
                idempotencyKey: idempotencyKey
            ))
            await contributionIdentity.complete(surface: commentScope, canonicalIntent: canonicalIntent)
            let post = await renderedMutationPost(response.post, client: client)
            apply(mutationPost: post)
        })
    }

    func reloadCurrentThread() async {
        if let focusedCommentId {
            await loadPermalink(targetCommentId: focusedCommentId)
        } else {
            await loadThread()
        }
    }

    private func setBookmark(postId: String, predicate: String, active: Bool) {
        var bookmarks = bookmarksByPostId[postId] ?? [:]
        bookmarks[predicate] = active
        bookmarksByPostId[postId] = bookmarks
    }

    func mutate(
        replyDraft: UUID? = nil,
        reload: Bool = false,
        rollback: @escaping () -> Void = {},
        operation: () async throws -> Void
    ) async {
        guard communityReviewState?.isReadOnly != true else {
            rollback()
            return
        }
        replyLimit = nil
        mutationState = .loading
        do {
            try await emailVerificationGate.perform(rollbackOnFailure: rollback) {
                try await operation()
            }
            mutationState = .loaded
            if reload {
                await reloadCurrentThread()
            }
        } catch let error as ContributionAdmissionFailure {
            if let replyDraft, let notice = PostingLimitNotice(error) {
                replyLimit = (replyDraft, notice)
            }
            mutationState = .error(.api(statusCode: error.statusCode, preconditionCode: error.code))
        } catch let error as VouchaError {
            mutationState = .error(error)
        } catch {
            mutationState = .error(.api(statusCode: 0, preconditionCode: nil))
        }
    }
}

private struct CommentThreadPostMutationResponse: Decodable {
    let post: Post
}
