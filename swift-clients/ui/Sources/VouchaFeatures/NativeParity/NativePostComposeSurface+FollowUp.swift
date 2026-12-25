import SwiftUI
import VouchaDesignSystem
import VouchaLocalization

extension NativePostComposeSurface {
    /// Names the form and shows the anonymity it inherits, which cannot be changed.
    @ViewBuilder
    func followUpHeading(viewModel: NativePostComposeViewModel) -> some View {
        if let followUp = viewModel.followUp {
            Text(UiMessages.string(.sharedExperienceSeriesAddFollowUp, locale: nativeUiLocale))
                .font(Typography.headline)
                .accessibilityAddTraits(.isHeader)
            if followUp.isAnonymous {
                Label(
                    UiMessages.string(.nativeSwiftModerationReportsReviewQueueAnonymous, locale: nativeUiLocale),
                    systemImage: "lock"
                )
                .font(Typography.subheadline)
                .foregroundStyle(Colors.secondaryLabel)
            }
        }
    }
}
