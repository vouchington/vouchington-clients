import Foundation
import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

extension ReviewDisputesViewModel {
    @discardableResult
    func savePublicResponse(for dispute: ReviewDispute) async -> Bool {
        guard canSave(dispute), let client else { return false }
        let draft = publicDraft(for: dispute)
        guard !draft.utf8.elementsEqual((dispute.publicResponse ?? "").utf8) else {
            setPublicResponseDraft(draft, for: dispute)
            return true
        }
        return await withMutation(dispute.id) {
            let response: ReviewDisputeResponse = try await client.send(
                .updateDisputeDraft(id: dispute.id, publicResponse: draft)
            )
            replaceWithTargetedOutcome(response.dispute)
        }
    }

    func approve(_ dispute: ReviewDispute) async {
        guard canApprove(dispute), let client else { return }
        let draft = publicDraft(for: dispute)
        let epoch = client.sessionEpoch
        _ = await withMutation(dispute.id, marksAmbiguous: true) {
            if !draft.utf8.elementsEqual((dispute.publicResponse ?? "").utf8) {
                let saved: ReviewDisputeResponse = try await client.send(
                    .updateDisputeDraft(id: dispute.id, publicResponse: draft), expectedSessionEpoch: epoch
                )
                guard epoch == client.sessionEpoch, saved.dispute.id == dispute.id else { return }
                replaceWithTargetedOutcome(saved.dispute)
            }
            do {
                let approved: ReviewDisputeResponse = try await client.send(
                    .disputeApproval(id: dispute.id, publicResponse: draft), expectedSessionEpoch: epoch
                )
                guard epoch == client.sessionEpoch else { return }
                ambiguousDisputeIds.remove(dispute.id)
                replaceWithTargetedOutcome(approved.dispute)
            } catch let error as VouchaError where error.isApprovalConflict {
                guard epoch == client.sessionEpoch else { return }
                approvalConflicts.insert(dispute.id)
                guard selectedDetailId == nil || selectedDetailId == dispute.id else { return }
                await loadDetail(id: dispute.id)
            }
        }
    }

    func deliver(_ dispute: ReviewDispute) async {
        guard canDeliver(dispute), let client else { return }
        _ = await withMutation(dispute.id, marksAmbiguous: true) {
            let response: ReviewDisputeResponse = try await client.send(.disputeDelivery(id: dispute.id))
            ambiguousDisputeIds.remove(dispute.id)
            replaceWithTargetedOutcome(response.dispute)
        }
    }

    func resolve(_ dispute: ReviewDispute, action: ReviewDisputeResolutionAction) async {
        guard canResolve(dispute, action: action), let client else { return }
        _ = await withMutation(dispute.id, marksAmbiguous: true) {
            let response: ReviewDisputeResponse = try await client.send(
                .disputeResolution(id: dispute.id, action: action)
            )
            replaceWithTargetedOutcome(response.dispute)
        }
    }

    func rerunAI(for dispute: ReviewDispute) async {
        guard canRerun(dispute), let client else { return }
        _ = await withMutation(dispute.id) {
            try Task.checkCancellation()
            guard let reserved = rerunAdmissions.admit(dispute.id, owner: rerunOwner) else { return }
            try await enqueueRerun(dispute.id, token: reserved.token, client: client)
            for attempt in 0 ..< rerunPollAttempts {
                try Task.checkCancellation()
                guard let held = pendingRerun(for: dispute.id), held.token == reserved.token else { return }
                let refreshed: ReviewDisputeResponse = try await client.send(.dispute(id: dispute.id))
                try Task.checkCancellation()
                if held.isSettled(by: refreshed.dispute) {
                    replaceWithTargetedOutcome(refreshed.dispute, preservingUnconfirmedPublicDraft: true)
                    try throwIfEnded(held, in: refreshed.dispute)
                    return
                }
                if attempt + 1 < rerunPollAttempts {
                    try await rerunPollDelay()
                }
            }
            throw rerunError(.nativeSwiftReviewDisputesRerunStillProcessing)
        }
    }

    /// GET only. An admission whose run was never named ends only when the dispute can no
    /// longer be re-run; the POST is never repeated to find out.
    func refreshAmbiguousMutation(for disputeId: String) async {
        let held = pendingRerun(for: disputeId)
        guard held != nil || ambiguousDisputeIds.contains(disputeId), canAccess, let client else { return }
        _ = await withMutation(disputeId) {
            let response: ReviewDisputeResponse = try await client.send(.dispute(id: disputeId))
            ambiguousDisputeIds.remove(disputeId)
            replaceWithTargetedOutcome(response.dispute, preservingUnconfirmedPublicDraft: true)
            guard let held else { return }
            try throwIfEnded(held, in: response.dispute)
            guard held.isSettled(by: response.dispute) else {
                throw rerunError(.nativeSwiftReviewDisputesRerunStillProcessing)
            }
        }
    }

    private func enqueueRerun(_ disputeId: String, token: UUID, client: APIClient) async throws {
        let queued: ReviewDisputeQueueResponse
        do {
            // Not cancelled with the card: only this response names the admitted run.
            queued = try await Task<ReviewDisputeQueueResponse, Error> {
                try await client.send(.disputeResolutionDrafts(id: disputeId))
            }.value
        } catch {
            if !isAmbiguous(error) {
                rerunAdmissions.remove(disputeId, owner: rerunOwner, token: token)
            }
            throw error
        }
        guard queued.queued else {
            rerunAdmissions.remove(disputeId, owner: rerunOwner, token: token)
            throw rerunError(.nativeSwiftReviewDisputesRerunNotQueued)
        }
        rerunAdmissions.record(queued.runId, reportId: disputeId, owner: rerunOwner, token: token)
    }

    private func withMutation(
        _ disputeId: String,
        marksAmbiguous: Bool = false,
        operation: () async throws -> Void
    ) async -> Bool {
        guard mutatingDisputeId == nil else { return false }
        mutatingDisputeId = disputeId
        errorMessage = nil
        defer { mutatingDisputeId = nil }
        do {
            try await operation()
            return true
        } catch {
            if marksAmbiguous, isAmbiguous(error) {
                ambiguousDisputeIds.insert(disputeId)
            }
            errorMessage = message(for: error)
            return false
        }
    }

    private func isAmbiguous(_ error: Error) -> Bool {
        if error is CancellationError {
            return true
        }
        if error is URLError {
            return true
        }
        guard let error = error as? VouchaError else { return false }
        switch error {
        case .network, .cancelled, .decodingFailed:
            return true
        case let .api(statusCode, _), let .apiMessage(statusCode, _, _):
            return statusCode == 0 || statusCode == 408 || statusCode >= 500
        default:
            return false
        }
    }
}
