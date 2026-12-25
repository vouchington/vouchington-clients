import VouchaLocalization
import VouchaModels

/// What a moderation history row says about its post. Titles and rules are other people's text.
struct CommunityModlogDetails: Equatable {
    var title: UiVerbatimText?
    var declaredLanguage: String?
    var detectedLanguage: String?
    var targetPath: String?
    var rule: UiVerbatimText?
    var reinstateSourceKey: String?

    init?(entry: CommunityModlogEntry, in response: CommunityModlogResponse) {
        if let automodRule = response.automodRules?[entry.id] {
            rule = automodRule.ruleText?.trimmedOrNil.map {
                .message(.extractedCommunitiesModQueuePostsAutomodRule2a7d4b18, parameters: ["rule": $0])
            } ?? .message(.moderationModlogAutomodActed)
        }
        if let post = entry.postId.flatMap({ response.posts?[$0] }) {
            apply(post, offersReinstate: entry.actionType == "remove" || entry.actionType == "reject")
        }
        if title == nil, rule == nil { return nil }
    }

    private mutating func apply(_ post: CommunityModlogPost, offersReinstate: Bool) {
        let isComment = post.postType == .comment
        if offersReinstate { reinstateSourceKey = post.reinstateSourceKey }
        switch post.titleState {
        case .deleted:
            title = .message(isComment ? .moderationModlogCommentDeleted : .moderationModlogPostDeleted)
        case .unavailable:
            title = .message(isComment ? .moderationModlogCommentUnavailable : .moderationModlogPostUnavailable)
        case .shown:
            if let authored = post.title?.trimmedOrNil {
                title = .userContent(authored)
                declaredLanguage = post.declaredLanguage
                detectedLanguage = post.linguaRsDetectedLanguage
            } else {
                title = .message(isComment
                    ? .moderationModlogComment
                    : .extractedCommunitiesCommunityAutomodReviewActionUntitledPost45419482)
            }
            if post.canOpen { targetPath = Self.path(post) }
        }
    }

    private static func path(_ post: CommunityModlogPost) -> String? {
        guard post.postType == .comment else {
            return NativeBookmarkRow.postPath(type: post.postType, id: post.id, slug: post.slug)
        }
        guard let rootId = post.rootPostId, let rootType = post.rootPostType,
              let root = NativeBookmarkRow.postPath(type: rootType, id: rootId, slug: post.rootSlug)
        else { return nil }
        return "\(root)/comment/\(post.id)"
    }
}
