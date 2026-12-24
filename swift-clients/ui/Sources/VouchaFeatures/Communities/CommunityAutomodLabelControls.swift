import SwiftUI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

/// The two labels a held or approved post's recent action accepts. Neither changes the post.
struct CommunityAutomodLabelControls: View {
    @Environment(\.locale)
    private var locale
    let viewModel: CommunityDetailViewModel
    let sourceKey: String
    let state: CommunityAutomodActionCurrentState

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.xs) {
            Text(UiMessages.string(explanation, locale: locale))
                .foregroundStyle(.secondary)
            HStack {
                labelButton(
                    isApproval
                        ? .extractedCommunitiesCommunityAutomodReviewActionWrongApproval7b34e1a8
                        : .extractedCommunitiesCommunityAutomodReviewActionWrongHoldB4a2e817,
                    identifier: "wrong",
                    outcome: .falsePositive
                )
                labelButton(
                    isApproval
                        ? .extractedCommunitiesCommunityAutomodReviewActionCorrectApprovalE5a90c26
                        : .extractedCommunitiesCommunityAutomodReviewActionCorrectHoldD17f4a09,
                    identifier: "correct",
                    outcome: .truePositive
                )
            }
        }
    }

    private var isApproval: Bool {
        state == .approved
    }

    private var explanation: UiMessageKey {
        isApproval
            ? .extractedCommunitiesCommunityAutomodReviewActionRemoveItFromThePostPage90e2b7d4
            : .extractedCommunitiesCommunityAutomodReviewActionApproveOrRejectItInThe5f8c1d63
    }

    private func labelButton(
        _ title: UiMessageKey,
        identifier: String,
        outcome: CommunityAutomodFeedbackOutcome
    ) -> some View {
        Button(UiMessages.string(title, locale: locale)) {
            Task { await viewModel.labelAutomodAction(sourceKey: sourceKey, outcome: outcome) }
        }
        .accessibilityIdentifier("community-automod-\(identifier)-\(isApproval ? "approval" : "hold")-\(sourceKey)")
    }
}
