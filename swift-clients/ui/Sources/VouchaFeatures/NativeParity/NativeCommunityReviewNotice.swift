import SwiftUI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

/// Shows the community decision to the author or a community moderator.
struct NativeCommunityReviewNotice: View {
    @Environment(\.locale)
    private var nativeUiLocale
    let state: CommunityReviewState
    let reason: String?

    /// An unknown state reads as waiting for approval, as on the web.
    static func textKeys(for state: CommunityReviewState) -> (title: UiMessageKey, description: UiMessageKey) {
        if state == .communityRejected {
            return (.moderationNoticesCommunityRejectedTitle, .moderationNoticesCommunityRejectedDescription)
        }
        if state == .communityRemoved {
            return (.moderationNoticesCommunityRemovedTitle, .moderationNoticesCommunityRemovedDescription)
        }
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
                systemImage: state == .automodHeld || state.isReadOnly ? "exclamationmark.shield" : "clock"
            )
            .font(Typography.headline)
            Text(UiMessages.string(keys.description, locale: nativeUiLocale))
                .font(Typography.subheadline)
                .foregroundStyle(Colors.secondaryLabel)
            if let reason, !reason.trimmed.isEmpty {
                Text(UiMessages.string(.moderationNoticesCommunityRejectedReasonLabel, locale: nativeUiLocale))
                    .font(Typography.subheadline.bold())
                Text(verbatim: UiMessages.string(.userContent(reason), locale: nativeUiLocale))
            }
        }
        .accessibilityIdentifier("community-review-notice")
    }
}
