import SwiftUI
import VouchaDesignSystem
import VouchaLocalization

/// What to do about a reinstated post that is waiting for approval again.
struct CommunityReturnedToQueueActions: View {
    @Environment(\.locale)
    private var locale

    let openQueue: () -> Void

    var body: some View {
        Text(UiMessages.string(.moderationReinstateApproveToPublish, locale: locale))
            .font(Typography.caption)
        Button(
            UiMessages.string(.moderationReinstateOpenQueue, locale: locale),
            systemImage: "tray.full",
            action: openQueue
        )
        .accessibilityIdentifier("community-reinstate-open-queue")
    }
}
