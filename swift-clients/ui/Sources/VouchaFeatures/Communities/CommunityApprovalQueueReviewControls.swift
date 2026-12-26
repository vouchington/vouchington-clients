import SwiftUI
import VouchaDesignSystem
import VouchaLocalization

/// Approve and reject for one waiting post.
struct CommunityApprovalQueueReviewControls: View {
    @Environment(\.locale)
    private var locale
    let viewModel: CommunityApprovalQueueViewModel
    let postId: String
    /// The version of the post this row shows.
    let reviewVersion: String?
    let authorSeesRejectionReason: Bool
    let onReviewed: (UiMessage) -> Void

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.xs) {
            if viewModel.rejectionDrafts[postId] != nil {
                rejectionForm
            } else {
                HStack {
                    Button(text(.nativeSwiftCommonApprove), systemImage: "checkmark.circle") {
                        Task {
                            if await viewModel.approve(postId: postId, reviewVersion: reviewVersion) {
                                onReviewed(UiMessage(.nativeSwiftCommunityStatusApprovedPost))
                            }
                        }
                    }
                    .disabled(reviewVersion?.isEmpty != false)
                    .accessibilityIdentifier("community-approval-approve-\(postId)")
                    Button(text(.nativeSwiftCommunitiesReject), systemImage: "xmark.circle") {
                        viewModel.startRejection(postId: postId)
                    }
                    .disabled(cannotReject)
                    .accessibilityIdentifier("community-approval-reject-\(postId)")
                }
                .disabled(isReviewing)
            }
            if let error = viewModel.reviewErrors[postId] {
                Text(verbatim: UiMessages.string(error, locale: locale))
                    .foregroundStyle(.red)
                    .accessibilityIdentifier("community-approval-error-\(postId)")
            }
        }
    }

    private var rejectionForm: some View {
        VStack(alignment: .leading, spacing: Spacing.xs) {
            if !viewModel.isStaff, authorSeesRejectionReason {
                Text(text(.moderationRejectPostAuthorSeesReason))
                    .font(Typography.subheadline)
            }
            TextField(
                text(reasonLabel),
                text: Binding(
                    get: { viewModel.rejectionDrafts[postId] ?? "" },
                    set: { viewModel.setRejectionReason($0, postId: postId) }
                )
            )
            .textFieldStyle(.roundedBorder)
            .accessibilityIdentifier("community-approval-reason-\(postId)")
            HStack {
                Button(text(.nativeSwiftCommunitiesReject), systemImage: "xmark.circle") {
                    Task {
                        if await viewModel.reject(postId: postId, reviewVersion: reviewVersion) {
                            onReviewed(UiMessage(.nativeSwiftCommunityStatusRejectedPost))
                        }
                    }
                }
                .disabled(cannotReject)
                .accessibilityIdentifier("community-approval-confirm-reject-\(postId)")
                Button(text(.nativeSwiftCommonCancel)) {
                    viewModel.cancelRejection(postId: postId)
                }
                .accessibilityIdentifier("community-approval-cancel-reject-\(postId)")
            }
        }
        .disabled(isReviewing)
    }

    /// Staff always send a private note. The server determines visibility for community moderators.
    private var reasonLabel: UiMessageKey {
        viewModel.isStaff
            ? .extractedModerationStaffPrivateNotePrivateNoteTheAuthorDoesNotC5d20bca
            : .nativeSwiftCommunitiesRejectReason
    }

    private var cannotReject: Bool {
        !viewModel.isStaff && reviewVersion?.isEmpty != false
    }

    private var isReviewing: Bool {
        viewModel.reviewingPostIds.contains(postId)
    }

    private func text(_ key: UiMessageKey) -> String {
        UiMessages.string(key, locale: locale)
    }
}
