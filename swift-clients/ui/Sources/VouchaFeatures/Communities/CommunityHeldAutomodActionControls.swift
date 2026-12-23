import SwiftUI
import VouchaDesignSystem
import VouchaLocalization

/// The two labels a held post's recent action accepts.
struct CommunityHeldAutomodActionControls: View {
    @Environment(\.locale)
    private var locale
    let viewModel: CommunityDetailViewModel
    let sourceKey: String

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.xs) {
            Text(UiMessages.string(
                .extractedCommunitiesCommunityAutomodReviewActionApproveOrRejectItInThe5f8c1d63,
                locale: locale
            ))
            .foregroundStyle(.secondary)
            HStack {
                Button(UiMessages.string(
                    .extractedCommunitiesCommunityAutomodReviewActionWrongHoldB4a2e817,
                    locale: locale
                )) {
                    Task { await viewModel.labelHeldAutomodAction(sourceKey: sourceKey, outcome: .falsePositive) }
                }
                .accessibilityIdentifier("community-automod-wrong-hold-\(sourceKey)")
                Button(UiMessages.string(
                    .extractedCommunitiesCommunityAutomodReviewActionCorrectHoldD17f4a09,
                    locale: locale
                )) {
                    Task { await viewModel.labelHeldAutomodAction(sourceKey: sourceKey, outcome: .truePositive) }
                }
                .accessibilityIdentifier("community-automod-correct-hold-\(sourceKey)")
            }
        }
    }
}
