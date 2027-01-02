import SwiftUI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

struct CommentThreadPlaceholderHeader: View {
    @Environment(\.locale)
    private var nativeUiLocale
    let post: Post
    let isRoot: Bool
    let isCollapsed: Bool
    let directReplyCount: Int?
    var directReplyCountCapped = false
    let collapseIsLoading: Bool
    let onToggleCollapse: () -> Void

    var body: some View {
        HStack(spacing: Spacing.sm) {
            if !isRoot {
                Button(action: onToggleCollapse) {
                    Image(systemName: isCollapsed ? "chevron.right" : "chevron.down")
                }
                .buttonStyle(.plain)
                .disabled(collapseIsLoading)
            }
            Text(UiMessages.string(
                post.placeholderState == "unmoderated" ? .nativeSwiftModerationReportsPending
                    : .nativeSwiftPresentationValuesDeleted,
                locale: nativeUiLocale
            ))
            CollapsedReplyCount(isCollapsed: isCollapsed, count: directReplyCount, capped: directReplyCountCapped)
        }
        .accessibilityIdentifier("comment-placeholder")
    }

}

struct CollapsedReplyCount: View {
    @Environment(\.locale)
    private var locale
    let isCollapsed: Bool
    let count: Int?
    let capped: Bool

    var body: some View {
        if isCollapsed, let count {
            Text(verbatim: UiMessages.postCount(count, capped: capped, unit: "reply", locale: locale))
                .accessibilityIdentifier("comment-direct-reply-count")
        }
    }
}
