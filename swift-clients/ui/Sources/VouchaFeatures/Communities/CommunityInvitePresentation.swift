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
            if case let .username(username, _) = person {
                title = .userContent("@\(username)")
            } else {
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
        // "Declined" is not published to native clients; "Rejected" is the closest existing label.
        case .declined: .nativeModerationSummaryDispositionReject
        case .revoked: .nativeSwiftIntegrityRevoked
        }
    }
}
