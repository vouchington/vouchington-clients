import VouchaLocalization
import VouchaModels

/// How screens name an account, matching the web. Account IDs only ever appear in link paths.
enum AccountNamePresentation {
    static func moderationActor(_ displayName: String?, _ username: String?, isDeleted: Bool) -> UiVerbatimText {
        if isDeleted { return .message(.sharedUserDeletedUser) }
        return name(displayName, username) ?? .message(.sharedUserUnnamedUser)
    }

    /// The first name the response includes, else "Deleted user".
    static func label(_ names: String?...) -> UiVerbatimText {
        first(names) ?? CommunityModmailPresentation.name(.deleted)
    }

    /// The first name the response includes, for places where the web shows no one without a name.
    static func name(_ names: String?...) -> UiVerbatimText? {
        first(names)
    }

    /// The author a post card names, chosen as the web's card does: the username, else the display
    /// name, else no one. `PostCard` itself drops the name of an anonymous or deleted post.
    static func cardAuthor(of post: Post) -> UiVerbatimText? {
        name(post.createdBy?.username, post.createdBy?.displayAccount?.name)
    }

    /// The byline of a thread post. The server withholds `createdBy` for anonymous posts and
    /// deleted accounts, and from the reply it returns to the person who just wrote it.
    static func author(of post: Post, viewerId: String?) -> UiVerbatimText {
        if let user = post.createdBy {
            return label(user.displayAccount?.name, user.username)
        }
        if post.isAnonymous {
            return .message(.nativeSwiftModerationReportsReviewQueueAnonymous)
        }
        if let viewerId, post.createdById == viewerId {
            return .message(.nativeSwiftChatYou)
        }
        return .message(.nativeSwiftPresentationValuesDeleted)
    }

    /// A roster entry: an account without a name, or missing from `users`, is unknown.
    static func member(_ user: PublicUser?) -> UiVerbatimText {
        first([user?.username, user?.displayAccount?.name, user?.name]) ?? unknownMember
    }

    /// The same rule for route previews, which decode `users` as generic entities.
    static func member(_ user: NativeGenericEntity?) -> UiVerbatimText {
        first([user?.username, user?.name]) ?? unknownMember
    }

    private static var unknownMember: UiVerbatimText {
        .message(.extractedCommunitiesCommunityMemberRowUnknownUser0bca6947)
    }

    private static func first(_ names: [String?]) -> UiVerbatimText? {
        names.lazy.compactMap { $0?.trimmedOrNil }.first.map(UiVerbatimText.userContent)
    }
}
