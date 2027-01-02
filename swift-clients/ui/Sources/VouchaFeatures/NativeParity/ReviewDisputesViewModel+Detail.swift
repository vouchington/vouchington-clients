import VouchaLocalization
import VouchaModels

extension ReviewDisputesViewModel {
    func loadDetail(id: String) async {
        guard canAccess, let client else { return }
        let conflict = approvalConflicts.contains(id)
        let epoch = client.sessionEpoch
        detailRevision += 1
        let revision = detailRevision
        let expectedOutcomeRevision = targetedOutcomeRevision
        isLoadingDetail = true
        defer {
            if revision == detailRevision { isLoadingDetail = false }
        }
        detailError = nil
        errorMessage = nil
        selectedDetailId = id
        detailReviewDispute = nil
        do {
            let response: ReviewDisputeResponse = try await client.send(
                .dispute(id: id, primary: conflict), expectedSessionEpoch: epoch
            )
            try Task.checkCancellation()
            guard epoch == client.sessionEpoch else { return }
            guard response.dispute.id == id else { throw StaffApprovalError.mismatchedDetail }
            guard revision == detailRevision,
                  expectedOutcomeRevision == targetedOutcomeRevision || detailReviewDispute?.id != id
            else { return }
            replaceWithTargetedOutcome(response.dispute, preservingUnconfirmedPublicDraft: !conflict)
            if approvalConflicts.remove(id) != nil {
                errorMessage = .message(.sharedModerationApprovalConflict)
            }
        } catch is CancellationError where !conflict {
            return
        } catch {
            guard revision == detailRevision,
                  expectedOutcomeRevision == targetedOutcomeRevision || detailReviewDispute?.id != id
            else { return }
            detailError = message(for: error)
        }
    }
}
