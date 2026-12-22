/// Who a modmail row names, matching the web. Account IDs only ever appear inside profile paths.
public enum CommunityModmailPerson: Equatable, Sendable {
    case anonymous
    case deleted
    case username(String, profilePath: String)
    /// An active account without a username.
    case member(profilePath: String)

    public var profilePath: String? {
        switch self {
        case .anonymous, .deleted: nil
        case let .username(_, profilePath), let .member(profilePath): profilePath
        }
    }

    init(userId: String, username: String?, deleted: Bool) {
        if deleted {
            self = .deleted
        } else if let username {
            self = .username(username, profilePath: "/user/\(username)")
        } else {
            self = .member(profilePath: "/user/\(userId)")
        }
    }
}

public extension CommunityModmailThread {
    var subjectPerson: CommunityModmailPerson {
        guard let subjectUserId else { return .anonymous }
        return .init(userId: subjectUserId, username: subjectUsername, deleted: subjectDeleted)
    }

    var assignedModeratorPerson: CommunityModmailPerson? {
        assignedModeratorUserId.map {
            .init(userId: $0, username: assignedModeratorUsername, deleted: assignedModeratorDeleted)
        }
    }

    /// The rule for `/messages/modmail/`: anyone but the subject is staff, and an unknown viewer is not.
    func isViewedByStaff(currentUserId: String?) -> Bool {
        currentUserId != nil && currentUserId != subjectUserId
    }
}
