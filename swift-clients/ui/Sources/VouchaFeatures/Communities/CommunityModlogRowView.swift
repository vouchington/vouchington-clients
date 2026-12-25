import SwiftUI
import VouchaDesignSystem
import VouchaLocalization

/// A moderation history row with its post, its automod rule and the offer to reinstate.
struct CommunityModlogRowView: View {
    @Environment(\.locale)
    var locale

    let viewModel: CommunityDetailViewModel
    let row: NativeRouteDestinationRow
    let details: CommunityModlogDetails
    let onNavigate: (String) -> Void
    /// Keeps the reader on this row when its button is disabled or goes away.
    let keepFocus: () -> Void

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.xs) {
            NativeSurfaceRow(row: row)
            title
            if let rule = details.rule {
                Text(verbatim: UiMessages.string(rule, locale: locale))
                    .font(Typography.caption)
                    .foregroundStyle(.secondary)
                    .accessibilityIdentifier("community-modlog-rule-\(row.id)")
            }
            if details.reinstateSourceKey != nil {
                Button(
                    UiMessages.string(
                        .extractedCommunitiesCommunityAutomodReviewActionReinstate67cbd550,
                        locale: locale
                    ),
                    systemImage: "arrow.counterclockwise"
                ) {
                    keepFocus()
                    Task {
                        await viewModel.reinstateModlogPost(rowId: row.id)
                        keepFocus()
                    }
                }
                .disabled(viewModel.modlogReinstate.sendingRowId != nil)
                .accessibilityIdentifier("community-modlog-reinstate-\(row.id)")
            }
            if viewModel.modlogReinstate.resultRowId == row.id, let result = viewModel.modlogReinstate.result {
                Text(UiMessages.string(result, locale: locale))
                    .font(Typography.caption)
                    .accessibilityIdentifier("community-modlog-result-\(row.id)")
                if result == UiMessage(.moderationModlogReturnedToQueue) {
                    CommunityReturnedToQueueActions(openQueue: viewModel.openReturnedPostQueue)
                }
            }
        }
    }

    @ViewBuilder
    private var title: some View {
        if let title = details.title {
            let text = Text(verbatim: UiMessages.string(title, locale: locale))
                .authoredContentLanguage(declared: details.declaredLanguage, detected: details.detectedLanguage)
            if let path = details.targetPath {
                Button {
                    onNavigate(path)
                } label: {
                    text
                }
                .buttonStyle(.borderless)
                .accessibilityIdentifier("community-modlog-post-\(row.id)")
            } else {
                text.accessibilityIdentifier("community-modlog-post-\(row.id)")
            }
        }
    }
}
