import VouchaCore
import VouchaLocalization
import VouchaModels

extension ReviewDisputesViewModel {
    func replace(with dispute: ReviewDispute) {
        releaseRerun(settledBy: dispute)
        if selectedDetailId == nil || selectedDetailId == dispute.id {
            detailReviewDispute = dispute
        }
        publicResponseDrafts[dispute.id] = publicDraftSeed(for: dispute)
        locallyEditedPublicResponseIds.remove(dispute.id)
        summaryPagination.replaceItems(summaryPagination.items.compactMap { summary in
            guard summary.id == dispute.id else { return summary }
            return dispute.status == selectedStatus ? summary.updating(from: dispute) : nil
        })
        guard dispute.status == selectedStatus else {
            disputes.removeAll { $0.id == dispute.id }
            return
        }
        if let index = disputes.firstIndex(where: { $0.id == dispute.id }) {
            disputes[index] = dispute
        } else {
            disputes.insert(dispute, at: 0)
        }
    }

    func replaceWithTargetedOutcome(
        _ dispute: ReviewDispute,
        preservingUnconfirmedPublicDraft: Bool = false
    ) {
        targetedOutcomeRevision += 1
        let localDraft = publicResponseDrafts[dispute.id]
        let shouldPreserveDraft = preservingUnconfirmedPublicDraft
            && dispute.approvedAt == nil && dispute.sentAt == nil
            && locallyEditedPublicResponseIds.contains(dispute.id)
            && dispute.publicResponse != localDraft
        replace(with: dispute)
        if shouldPreserveDraft, let localDraft {
            publicResponseDrafts[dispute.id] = localDraft
            locallyEditedPublicResponseIds.insert(dispute.id)
        }
    }

    func setPublicResponseDraft(_ draft: String, for dispute: ReviewDispute) {
        guard canEdit(dispute) else { return }
        publicResponseDrafts[dispute.id] = draft
        if draft == publicDraftSeed(for: dispute) {
            locallyEditedPublicResponseIds.remove(dispute.id)
        } else {
            locallyEditedPublicResponseIds.insert(dispute.id)
        }
    }

    func publicDraft(for dispute: ReviewDispute) -> String {
        if dispute.approvedAt != nil || dispute.sentAt != nil { return dispute.publicResponse ?? "" }
        return publicResponseDrafts[dispute.id] ?? publicDraftSeed(for: dispute)
    }

    func message(for error: Error) -> UiVerbatimText {
        if error is StaffApprovalError { return .message(.nativeSwiftReviewDisputesGenericError) }
        if let error = error as? VouchaError {
            return error.errorDescription.map(UiVerbatimText.verbatim)
                ?? .message(.nativeSwiftReviewDisputesGenericError)
        }
        return .verbatim(error.localizedDescription)
    }

    private func publicDraftSeed(for dispute: ReviewDispute) -> String {
        dispute.publicResponse ?? dispute.aiPublicResponse ?? ""
    }
}
