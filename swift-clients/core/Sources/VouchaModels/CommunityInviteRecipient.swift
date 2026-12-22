/// Who an invite row names, matching the web. Account IDs only ever appear inside profile paths.
public enum CommunityInviteRecipient: Equatable, Sendable {
    case email(String)
    case person(CommunityModmailPerson)
}

/// Matches the web: revoking wins over an answer, and accepting wins over declining.
public enum CommunityInviteStatus: Equatable, Sendable {
    case pending
    case accepted
    case declined
    case revoked
}

public extension CommunityInvite {
    /// `users` is the sideload of the page that delivered this invite.
    func recipient(users: [String: PublicUser]) -> CommunityInviteRecipient {
        if let invitedEmail {
            return .email(invitedEmail)
        }
        guard let user = invitedUserId.flatMap({ users[$0] }) else {
            return .person(.deleted)
        }
        return .person(.init(userId: user.id, username: user.username, deleted: false))
    }

    var status: CommunityInviteStatus {
        if revokedAt != nil { return .revoked }
        if acceptedAt != nil { return .accepted }
        return declinedAt == nil ? .pending : .declined
    }
}
