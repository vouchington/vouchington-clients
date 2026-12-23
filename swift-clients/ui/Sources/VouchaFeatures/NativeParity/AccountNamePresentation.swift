import VouchaLocalization
import VouchaModels

/// How screens name an account, matching the web. Account IDs only ever appear in link paths.
enum AccountNamePresentation {
    /// The first name the response includes, else "Deleted user".
    static func label(_ names: String?...) -> UiVerbatimText {
        first(names) ?? CommunityModmailPresentation.name(.deleted)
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
