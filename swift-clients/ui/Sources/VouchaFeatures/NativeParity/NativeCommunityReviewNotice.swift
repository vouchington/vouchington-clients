import SwiftUI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

/// Tells the author why their community post is hidden from others.
struct NativeCommunityReviewNotice: View {
    @Environment(\.locale)
    private var nativeUiLocale
    let state: CommunityReviewState

    /// An unknown state reads as waiting for approval, as on the web.
    static func textKeys(for state: CommunityReviewState) -> (title: UiMessageKey, description: UiMessageKey) {
        if state == .automodHeld {
            return (.moderationNoticesCommunityAutomodHeldTitle, .moderationNoticesCommunityAutomodHeldDescription)
        }
        return (.moderationNoticesCommunityPendingApprovalTitle, .moderationNoticesCommunityPendingApprovalDescription)
    }

    var body: some View {
        let keys = Self.textKeys(for: state)
        VStack(alignment: .leading, spacing: Spacing.xs) {
            Label(
                UiMessages.string(keys.title, locale: nativeUiLocale),
                systemImage: state == .automodHeld ? "exclamationmark.shield" : "clock"
            )
            .font(Typography.headline)
            Text(UiMessages.string(keys.description, locale: nativeUiLocale))
                .font(Typography.subheadline)
                .foregroundStyle(Colors.secondaryLabel)
        }
        .accessibilityIdentifier("community-review-notice")
    }
}
