import SwiftUI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

/// Tells the author why their community post is hidden from others. The producer has not published
/// its texts to Swift yet (#1068), so `textKeys` returns nil and nothing is shown.
struct NativeCommunityReviewNotice: View {
    @Environment(\.locale)
    private var nativeUiLocale
    let state: CommunityReviewState

    static func textKeys(for _: CommunityReviewState) -> (title: UiMessageKey, description: UiMessageKey)? {
        nil
    }

    var body: some View {
        if let keys = Self.textKeys(for: state) {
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
}
