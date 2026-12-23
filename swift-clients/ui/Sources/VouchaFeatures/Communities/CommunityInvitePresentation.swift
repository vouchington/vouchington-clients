import VouchaLocalization
import VouchaModels

enum CommunityInvitePresentation {
    static func row(_ invite: CommunityInvite, users: [String: PublicUser]) -> NativeRouteDestinationRow {
        let title: UiVerbatimText
        var profilePath: String?
        switch invite.recipient(users: users) {
        case let .email(email):
            title = .verbatim(email)
        case let .person(person):
            profilePath = person.profilePath
            switch person {
            case let .username(username, _):
                title = .userContent("@\(username)")
            case .member:
                // Modmail calls this account "Member"; an invite calls it "Unknown user".
                title = .message(.extractedCommunitiesCommunityMemberRowUnknownUser0bca6947)
            case .anonymous, .deleted:
                title = CommunityModmailPresentation.name(person)
            }
        }
        return .init(
            icon: "envelope",
            title: title,
            detail: .message(statusKey(invite.status)),
            targetPath: profilePath
        )
    }

    private static func statusKey(_ status: CommunityInviteStatus) -> UiMessageKey {
        switch status {
        case .pending: .nativeSwiftModerationReportsPending
        case .accepted: .nativeSwiftCommunitiesAccepted
        case .declined: .extractedCommunitiesInviteItemDeclinedDce083a2
        case .revoked: .nativeSwiftIntegrityRevoked
        }
    }
}
