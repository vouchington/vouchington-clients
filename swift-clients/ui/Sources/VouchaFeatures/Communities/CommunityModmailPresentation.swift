import VouchaLocalization
import VouchaModels

struct CommunityModmailPersonLabel: Equatable {
    let text: UiVerbatimText
    let profilePath: String?
}

/// One inbox thread. Its profile links and its thread link are separate actions.
struct CommunityModmailInboxEntry: Equatable {
    let id: String
    let subject: CommunityModmailPersonLabel
    let status: UiVerbatimText
    let assignee: CommunityModmailPersonLabel?
    let threadPath: String
    let threadTitle: UiVerbatimText
    let threadDescription: UiVerbatimText

    var row: NativeRouteDestinationRow {
        let summary = UiVerbatimText.joined([threadTitle, status])
        return .init(
            id: id,
            icon: "bubble.left.and.bubble.right",
            title: subject.text,
            detail: assignee.map { UiVerbatimText.joined([summary, $0.text], separator: " ") } ?? summary,
            targetPath: threadPath
        )
    }
}

struct CommunityModmailHeader: Equatable {
    let subject: CommunityModmailPersonLabel
    let assignee: CommunityModmailPersonLabel?

    var rows: [NativeRouteDestinationRow] {
        [row(subject, icon: "person.crop.circle")]
            + (assignee.map { [row($0, icon: "person.badge.shield.checkmark")] } ?? [])
    }

    private func row(_ label: CommunityModmailPersonLabel, icon: String) -> NativeRouteDestinationRow {
        .init(icon: icon, title: label.text, detail: .verbatim(""), targetPath: label.profilePath)
    }
}

enum CommunityModmailPresentation {
    static func inboxEntry(_ thread: CommunityModmailThread, slug: String) -> CommunityModmailInboxEntry {
        CommunityModmailInboxEntry(
            id: thread.id,
            subject: subject(thread, format: .extractedCommunitiesModmailInboxUserSubjectuserid8254fa04),
            status: .message(
                thread.resolvedAt == nil
                    ? .nativeSwiftRebasedRouteSurfacesOpen
                    : .nativeSwiftModerationAppealsResolved
            ),
            assignee: assignee(thread, format: .extractedCommunitiesModmailInboxAssignedToAssignedmodid8de12935),
            threadPath: "/communities/\(slug)/modmail/\(thread.id)",
            threadTitle: .message(
                .nativeSwiftRebasedRouteSurfacesThread,
                textParameters: ["id": .protocolValue(thread.id)]
            ),
            threadDescription: .message(.nativeSwiftCommunityRowsThread, parameters: ["id": thread.id])
        )
    }

    /// A moderator sees the member; a member sees the community instead of themselves.
    static func header(_ thread: CommunityModmailThread, isModerator: Bool) -> CommunityModmailHeader {
        CommunityModmailHeader(
            subject: isModerator
                ? subject(thread, format: .extractedThreadidModmailThreadClientMemberSubjectuseridD67b2b8c)
                : .init(text: .userContent(thread.communityName), profilePath: nil),
            assignee: assignee(thread, format: .extractedThreadidModmailThreadClientAssignedToAssignedmodid3baaa2ab)
        )
    }

    private static func subject(
        _ thread: CommunityModmailThread,
        format: UiMessageKey
    ) -> CommunityModmailPersonLabel {
        let person = thread.subjectPerson
        let text: UiVerbatimText = switch person {
        case .anonymous: .message(.extractedCommunitiesModmailInboxAnonymousRequest66f732e1)
        // A member without a username is shown as just "Member", without the format around it.
        case .member: memberText
        case .deleted, .username: .message(format, textParameters: ["subjectUserId": name(person)])
        }
        return .init(text: text, profilePath: person.profilePath)
    }

    private static func assignee(
        _ thread: CommunityModmailThread,
        format: UiMessageKey
    ) -> CommunityModmailPersonLabel? {
        thread.assignedModeratorPerson.map {
            .init(
                text: .message(format, textParameters: ["assignedModId": name($0)]),
                profilePath: $0.profilePath
            )
        }
    }

    private static func name(_ person: CommunityModmailPerson) -> UiVerbatimText {
        switch person {
        case .deleted: .message(.sharedUserDeletedUser)
        case let .username(username, _): .userContent(username)
        case .anonymous, .member: memberText
        }
    }

    private static var memberText: UiVerbatimText {
        .message(.extractedThreadidModmailThreadClientMember7c968fb7)
    }
}
