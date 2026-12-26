import Foundation
import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

extension CommunityModerationQueueEntry {
    /// The post a review acts on. `nil` when the entry is not about a post.
    var reviewablePostId: String? {
        entityType == "post" ? entityId.trimmedOrNil : nil
    }
}

/// Why a review of a post that has left the list was refused, with any reason the moderator typed.
struct CommunityApprovalReviewNotice: Equatable {
    let message: UiMessage
    let unsentReason: String?
}

extension CommunityApprovalQueueViewModel {
    private static let contentChangedCode = "COMMUNITY_POST_CONTENT_CHANGED"

    /// The server rejects a longer reason. It counts UTF-16 units.
    static let rejectionReasonUTF16Limit = 1_000

    func startRejection(postId: String) {
        rejectionDrafts[postId] = rejectionDrafts[postId] ?? ""
    }

    func cancelRejection(postId: String) {
        rejectionDrafts[postId] = nil
        reviewErrors[postId] = nil
    }

    func setRejectionReason(_ reason: String, postId: String) {
        guard rejectionDrafts[postId] != nil else { return }
        rejectionDrafts[postId] = reason.prefixByUTF16Length(Self.rejectionReasonUTF16Limit)
    }

    /// Returns `true` when the server accepted the review and the answer still applies.
    /// `reviewVersion` belongs to the row the moderator read. Without it nothing is sent.
    func approve(postId: String, reviewVersion: String?) async -> Bool {
        guard let reviewVersion, !reviewVersion.isEmpty else { return false }
        return await review(
            postId: postId,
            endpoint: .approveCommunityPostReview(
                idOrSlug: slug,
                postId: postId,
                reviewVersion: reviewVersion,
                reasonCode: isStaff ? "staff_approved" : nil
            )
        )
    }

    func reject(postId: String, reviewVersion: String?) async -> Bool {
        let text = rejectionDrafts[postId]?.trimmed ?? ""
        let rejection: CommunityPostRejection
        if isStaff {
            rejection = .staff(privateNote: text.trimmedOrNil)
        } else {
            guard let reviewVersion, !reviewVersion.isEmpty else { return false }
            rejection = .moderator(reason: text, reviewVersion: reviewVersion)
        }
        return await review(
            postId: postId,
            endpoint: .rejectCommunityPostReview(
                idOrSlug: slug,
                postId: postId,
                rejection: rejection
            ),
            changedMessage: .moderationRejectPostChangedNotRejected
        )
    }

    private func review(
        postId: String,
        endpoint: Endpoint,
        changedMessage: UiMessageKey = .extractedCommunitiesModQueuePostChangedReviewAgain5b2e9d14
    ) async -> Bool {
        guard canModerate, let client, !reviewingPostIds.contains(postId) else { return false }
        let generation = reviewGeneration
        reviewingPostIds.insert(postId)
        reviewErrors[postId] = nil
        reviewNotice = nil
        do {
            let _: EmptyResponse = try await client.send(endpoint)
        } catch {
            guard generation == reviewGeneration else { return false }
            if let error = error as? VouchaError, error.apiStatusCode == 409 {
                let key: UiMessageKey = error.apiCode == Self.contentChangedCode
                    ? changedMessage : .nativeCommunitiesPostAlreadyDecided
                await showConflict(UiMessage(key), postId: postId, generation: generation)
            } else {
                reviewingPostIds.remove(postId)
                reviewErrors[postId] = UiMessage(.nativeSwiftCommunityStatusActionFailed)
            }
            return false
        }
        guard generation == reviewGeneration else { return false }
        rejectionDrafts[postId] = nil
        pagination.replaceItems(pagination.items.filter { $0.reviewablePostId != postId })
        await refresh()
        reviewingPostIds.remove(postId)
        // The reread can find that access is gone.
        return generation == reviewGeneration
    }

    /// The post changed or was already decided: read the list again, then say so where it will be seen.
    private func showConflict(_ message: UiMessage, postId: String, generation: Int) async {
        await refresh()
        guard generation == reviewGeneration else { return }
        reviewingPostIds.remove(postId)
        if pagination.items.contains(where: { $0.reviewablePostId == postId }) {
            reviewErrors[postId] = message
        } else {
            reviewNotice = CommunityApprovalReviewNotice(
                message: message,
                unsentReason: rejectionDrafts[postId]?.trimmedOrNil
            )
        }
    }
}
