import Foundation
import Observation
import VouchaAPI
import VouchaLocalization
import VouchaModels

@Observable
@MainActor
final class ReviewDisputesViewModel {
    static let responseScalarLimit = 2_000

    let client: APIClient?
    let isSignedIn: Bool
    let isAdministrator: Bool
    let isSiteModerator: Bool
    let rerunPollAttempts: Int
    let rerunPollDelay: @Sendable () async throws -> Void
    let rerunAdmissions: ReportJudgementAdmissionStore
    let rerunOwner: AppealAIRerunOwner?

    var detailReviewDispute: ReviewDispute?
    var isLoadingDetail = false
    var detailError: UiVerbatimText?
    var approvalConflicts = Set<String>()
    var detailRevision = 0
    var selectedDetailId: String?

    var summaryPagination = CursorPaginationState<ReviewDisputeSummary>()

    var disputePagination = CursorPaginationState<ReviewDispute>()
    var disputes: [ReviewDispute] {
        get { disputePagination.items }
        set { disputePagination.replaceItems(newValue) }
    }

    var isLoading = false
    var mutatingDisputeId: String?
    var errorMessage: UiVerbatimText?
    var loadMoreErrorMessage: UiVerbatimText?
    var ambiguousDisputeIds: Set<String> = []
    var selectedStatus: ReviewDisputeStatus = .pending
    var publicResponseDrafts: [String: String] = [:]
    var locallyEditedPublicResponseIds: Set<String> = []
    var loadRevision = 0
    var targetedOutcomeRevision = 0
    var rerunTasks: [String: Task<Void, Never>] = [:]
    var rerunTaskGenerations: [String: Int] = [:]
    var rerunTaskGeneration = 0

    init(
        client: APIClient?,
        isSignedIn: Bool,
        isAdministrator: Bool,
        isSiteModerator: Bool,
        currentUserId: String? = nil,
        rerunAdmissions: ReportJudgementAdmissionStore? = nil,
        rerunPollAttempts: Int = 20,
        rerunPollDelay: @escaping @Sendable () async throws -> Void = {
            try await Task.sleep(for: .seconds(3))
        }
    ) {
        self.client = client
        self.rerunAdmissions = rerunAdmissions ?? (currentUserId == nil
            ? ReportJudgementAdmissionStore() : .session)
        rerunOwner = AppealAIRerunOwner(
            userId: currentUserId ?? (rerunAdmissions == nil ? UUID().uuidString : nil),
            baseURL: client?.baseURL
        )
        self.isSignedIn = isSignedIn
        self.isAdministrator = isAdministrator
        self.isSiteModerator = isSiteModerator
        self.rerunPollAttempts = rerunPollAttempts
        self.rerunPollDelay = rerunPollDelay
    }

    var canAccess: Bool {
        isSignedIn && (isAdministrator || isSiteModerator)
    }

    var isMutating: Bool {
        mutatingDisputeId != nil
    }

    func canSave(_ dispute: ReviewDispute) -> Bool {
        canEdit(dispute) && publicDraft(for: dispute).unicodeScalars.count <= Self.responseScalarLimit
    }

    func canApprove(_ dispute: ReviewDispute) -> Bool {
        canSave(dispute)
            && !publicDraft(for: dispute).trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
    }

    func canDeliver(_ dispute: ReviewDispute) -> Bool {
        canMutate(dispute) && dispute.approvedAt != nil && dispute.sentAt == nil
            && !ambiguousDisputeIds.contains(dispute.id)
            && publicDraft(for: dispute) == (dispute.publicResponse ?? "")
    }

    func canResolve(_ dispute: ReviewDispute, action _: ReviewDisputeResolutionAction) -> Bool {
        guard canMutate(dispute), dispute.sentAt != nil,
              !ambiguousDisputeIds.contains(dispute.id)
        else { return false }
        return true
    }

    func canRerun(_ dispute: ReviewDispute) -> Bool {
        canMutate(dispute) && dispute.approvedAt == nil && dispute.sentAt == nil
            && rerunOwner != nil && pendingRerun(for: dispute.id) == nil
    }

    func canEdit(_ dispute: ReviewDispute) -> Bool {
        canMutate(dispute) && dispute.approvedAt == nil && dispute.sentAt == nil
            && !disputes.contains { $0.id == dispute.id && ($0.approvedAt != nil || $0.sentAt != nil) }
    }

    func canMutate(_ dispute: ReviewDispute) -> Bool {
        canAccess && dispute.status == .pending && !isMutating && !approvalConflicts.contains(dispute.id)
            && !ambiguousDisputeIds.contains(dispute.id)
    }

    func startRerunAI(for dispute: ReviewDispute) {
        cancelRerunAI(for: dispute.id)
        rerunTaskGeneration += 1
        let generation = rerunTaskGeneration
        rerunTaskGenerations[dispute.id] = generation
        rerunTasks[dispute.id] = Task { [weak self] in
            guard let self else { return }
            await rerunAI(for: dispute)
            clearRerunTask(for: dispute.id, generation: generation)
        }
    }

    func cancelRerunAI(for disputeId: String) {
        rerunTaskGenerations.removeValue(forKey: disputeId)
        rerunTasks.removeValue(forKey: disputeId)?.cancel()
    }

    private func clearRerunTask(for disputeId: String, generation: Int) {
        guard rerunTaskGenerations[disputeId] == generation else { return }
        rerunTaskGenerations.removeValue(forKey: disputeId)
        rerunTasks.removeValue(forKey: disputeId)
    }
}
