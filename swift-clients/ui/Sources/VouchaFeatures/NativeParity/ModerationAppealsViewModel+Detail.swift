import VouchaLocalization
import VouchaModels

extension ModerationAppealsViewModel {
    func closeDetail(id: String) {
        guard selectedDetailId == id else { return }
        detailRevision += 1
        selectedDetailId = nil
        isLoadingDetail = false
    }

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
        detailModerationAppeal = nil
        do {
            let response: ModerationAppealEnvelope = try await client.send(
                .appeal(id: id, primary: conflict), expectedSessionEpoch: epoch
            )
            try Task.checkCancellation()
            guard epoch == client.sessionEpoch else { return }
            guard response.appeal.id == id else { throw StaffApprovalError.mismatchedDetail }
            guard revision == detailRevision,
                  expectedOutcomeRevision == targetedOutcomeRevision || detailModerationAppeal?.id != id
            else { return }
            reconcileAIReruns(from: [response.appeal])
            replace(with: response.appeal, preservingEditedDraft: !conflict)
            if approvalConflicts.remove(id) != nil {
                errorMessage = .message(.sharedModerationApprovalConflict)
            }
        } catch is CancellationError where !conflict {
            return
        } catch {
            guard revision == detailRevision,
                  expectedOutcomeRevision == targetedOutcomeRevision || detailModerationAppeal?.id != id
            else { return }
            detailError = message(for: error)
        }
    }
}
