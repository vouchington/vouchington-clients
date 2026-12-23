import Foundation
import VouchaAPI
import VouchaLocalization
import VouchaModels

extension CommunityModerationQueueEntry {
    /// The post a review acts on. `nil` when the entry is not about a post.
    var reviewablePostId: String? {
        let candidate = postId ?? (entityType == "post" ? entityId : nil)
        return candidate?.trimmedOrNil
    }
}

extension CommunityApprovalQueueViewModel {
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
    func approve(postId: String) async -> Bool {
        await review(
            postId: postId,
            endpoint: .approveCommunityPostReview(
                idOrSlug: slug,
                postId: postId,
                reasonCode: isStaff ? "staff_approved" : nil
            )
        )
    }

    func reject(postId: String) async -> Bool {
        let reason = rejectionDrafts[postId]?.trimmed ?? ""
        return await review(
            postId: postId,
            endpoint: .rejectCommunityPostReview(
                idOrSlug: slug,
                postId: postId,
                rejectionReason: reason,
                reasonCode: isStaff ? "staff_rejected" : nil,
                privateNote: isStaff ? reason.trimmedOrNil : nil
            )
        )
    }

    private func review(postId: String, endpoint: Endpoint) async -> Bool {
        guard canModerate, let client, !reviewingPostIds.contains(postId) else { return false }
        let generation = reviewGeneration
        reviewingPostIds.insert(postId)
        reviewErrors[postId] = nil
        do {
            let _: EmptyResponse = try await client.send(endpoint)
        } catch {
            guard generation == reviewGeneration else { return false }
            reviewingPostIds.remove(postId)
            reviewErrors[postId] = UiMessage(.nativeSwiftCommunityStatusActionFailed)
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
}
