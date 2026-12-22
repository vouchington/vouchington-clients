import VouchaCore
import VouchaLocalization
import VouchaModels

extension ReviewDisputesViewModel {
    /// The AI draft admission this account still holds for the dispute, if any.
    func pendingRerun(for disputeId: String) -> ReportJudgementAdmissionStore.Admission? {
        rerunAdmissions.admission(disputeId, owner: rerunOwner)
    }

    func needsStatusRefresh(_ disputeId: String) -> Bool {
        ambiguousDisputeIds.contains(disputeId) || pendingRerun(for: disputeId) != nil
    }

    func releaseRerun(settledBy dispute: ReviewDispute) {
        guard let held = pendingRerun(for: dispute.id), held.isSettled(by: dispute) else { return }
        rerunAdmissions.remove(dispute.id, owner: rerunOwner, token: held.token)
    }

    /// A pending admission owns the display until the row names its run, so a previous
    /// run's terminal status never shows beside a re-run that is still in flight.
    func aiDraftStatusKey(for dispute: ReviewDispute) -> UiMessageKey? {
        if let held = pendingRerun(for: dispute.id),
           held.runId == nil || dispute.aiDraftRequestedRunId != held.runId {
            return ModerationAIRunStatus.active.disputeDraftKey
        }
        return dispute.aiDraftRequestedRunStatus?.disputeDraftKey
    }

    func throwIfEnded(_ held: ReportJudgementAdmissionStore.Admission, in dispute: ReviewDispute) throws {
        if let ended = held.endedRunKey(in: dispute) {
            throw rerunError(ended)
        }
    }

    func rerunError(_ key: UiMessageKey) -> VouchaError {
        .unexpected(UiMessages.string(key, locale: .english))
    }
}

extension ReportJudgementAdmissionStore.Admission {
    /// The copy for the exact admitted run having failed or expired.
    func endedRunKey(in dispute: ReviewDispute) -> UiMessageKey? {
        guard let runId, dispute.aiDraftRequestedRunId == runId else { return nil }
        return switch dispute.aiDraftRequestedRunStatus {
        case .failed: .nativeSwiftReviewDisputesRerunFailed
        case .expired: .nativeSwiftReviewDisputesRerunExpired
        case .active, .succeeded, nil: nil
        }
    }

    /// Only the admitted run's own draft or end settles a re-run, apart from a change
    /// that means the dispute can no longer be re-run.
    func isSettled(by dispute: ReviewDispute) -> Bool {
        (runId != nil && dispute.aiDraftRunId == runId)
            || endedRunKey(in: dispute) != nil
            || dispute.approvedAt != nil
            || dispute.sentAt != nil
            || dispute.status != .pending
    }
}

extension ModerationAIRunStatus {
    /// The producer ships no succeeded copy for disputes, so a succeeded run shows no label.
    var disputeDraftKey: UiMessageKey? {
        switch self {
        case .active: .nativeSwiftReviewDisputesRerunStillProcessing
        case .succeeded: nil
        case .failed: .nativeSwiftReviewDisputesRerunFailed
        case .expired: .nativeSwiftReviewDisputesRerunExpired
        }
    }
}
