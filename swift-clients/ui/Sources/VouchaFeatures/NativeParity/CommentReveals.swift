import SwiftUI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

@MainActor
@Observable
final class CommentReveals {
    var ids: Set<String> = []

    func reason(for post: Post) -> UiMessageKey? {
        guard !post.isAnonymous, post.deletedAt == nil, !post.isCommentPlaceholder,
              !ids.contains(post.id) else { return nil }
        switch post.commentFoldReason {
        case "blocked": return .sharedCommentsBlocked
        case "muted": return .sharedCommentsMuted
        default: return nil
        }
    }
}

extension CommentThreadPostSection {
    var showsBodyContent: Bool {
        switch post.contentPresentation(viewerId: currentUserId, isStaffViewer: isStaffViewer) {
        case .content, .underReviewForStaff: true
        case .removedForAuthor, .unavailable: false
        }
    }

    @ViewBuilder
    var postMarkdown: some View {
        if let markdown = post.markdown, !markdown.isEmpty {
            NativeHtmlContent(
                html: post.html,
                fallback: markdown,
                declaredLanguage: post.declaredLanguage,
                detectedLanguage: post.linguaRsDetectedLanguage
            )
        }
    }
}
