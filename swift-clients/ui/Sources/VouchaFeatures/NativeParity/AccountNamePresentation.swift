import VouchaLocalization
import VouchaModels

/// How screens name an account, matching the web. Account IDs only ever appear in link paths.
enum AccountNamePresentation {
    /// The first name the response includes, else "Deleted user".
    static func label(_ names: String?...) -> UiVerbatimText {
        first(names) ?? CommunityModmailPresentation.name(.deleted)
    }

    /// A roster entry: an account without a name is still a member; one missing from `users` is deleted.
    static func member(_ user: PublicUser?) -> UiVerbatimText {
        guard let user else { return label() }
        return first([user.username, user.displayAccount?.name, user.name])
            ?? CommunityModmailPresentation.name(.member(profilePath: NativeUserProfileNavigationTarget.user(user)))
    }

    private static func first(_ names: [String?]) -> UiVerbatimText? {
        names.lazy.compactMap { $0?.trimmedOrNil }.first.map(UiVerbatimText.userContent)
    }
}
