import SwiftUI
import VouchaLocalization
import VouchaModels

public struct ProofVerifiedBadge: View {
    @Environment(\.locale)
    private var locale

    public init() {}

    public var body: some View {
        Text(UiMessages.string(.sharedProofVerified, locale: locale))
            .font(Typography.caption)
            .padding(.horizontal, Spacing.sm)
            .padding(.vertical, Spacing.xs)
            .overlay(Capsule().stroke(Colors.secondaryLabel))
    }
}

extension PostCard {
    @ViewBuilder
    var proofBadge: some View {
        if post.proofVerified == true, post.deletedAt == nil, post.placeholderState == nil,
           contentPresentation == .content || contentPresentation == .underReviewForStaff {
            ProofVerifiedBadge()
        }
    }

    var postTypeBadge: some View {
        Text(UiMessages.string(postTypeLabel, locale: nativeUiLocale))
            .font(Typography.caption2)
            .padding(.horizontal, Spacing.xs)
            .padding(.vertical, 2)
            .background(Colors.primary.opacity(0.1))
            .foregroundStyle(Colors.primary)
            .clipShape(Capsule())
    }

    private var postTypeLabel: UiMessageKey {
        switch post.postType {
        case .discussion: .nativeSwiftDesignSystemDiscussion
        case .review: .nativeSwiftDesignSystemReview
        case .experience: .nativeSwiftDesignSystemData
        case .comment: .nativeSwiftDesignSystemComment
        case .article: .nativeSwiftDesignSystemArticle
        case .link: .nativeSwiftDesignSystemLink
        case .blogPost: .nativeSwiftDesignSystemBlog
        case .story: .nativeSwiftDesignSystemStory
        case .topicRecommendation: .nativeSwiftDesignSystemRecommendation
        }
    }
}
