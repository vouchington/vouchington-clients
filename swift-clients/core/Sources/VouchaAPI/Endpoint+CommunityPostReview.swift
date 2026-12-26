import Foundation

private struct CommunityModerationStatusBody: Encodable {
    let status: String
    let reason: String?
    var reasonCode: String?
    var privateNote: String?
    var reviewVersion: String?
}

/// The text of a rejection, named for the box it was typed in. A rejection carries one of the two.
public enum CommunityPostRejection: Equatable, Sendable {
    /// Platform staff, whose review overrides the community's. The author does not see the note.
    case staff(privateNote: String?)
    /// A community moderator. The author sees the reason.
    case moderator(reason: String, reviewVersion: String)
}

public extension Endpoint {
    /// `reasonCode` is required from platform staff, whose review overrides the community's.
    /// `reviewVersion` is the one that came with the post the moderator read.
    static func approveCommunityPostReview(
        idOrSlug: String,
        postId: String,
        reviewVersion: String,
        reasonCode: String? = nil
    ) -> Endpoint {
        Endpoint(
            .PATCH,
            path: "/api/v1/communities/\(pathSegment(idOrSlug))/posts/\(pathSegment(postId))",
            body: CommunityModerationStatusBody(
                status: "approved",
                reason: nil,
                reasonCode: reasonCode,
                reviewVersion: reviewVersion
            )
        )
    }

    /// The server reads `private_note` from platform staff, along with the reason code it requires of
    /// them, and `reason` from a community moderator.
    static func rejectCommunityPostReview(
        idOrSlug: String,
        postId: String,
        rejection: CommunityPostRejection
    ) -> Endpoint {
        let body = switch rejection {
        case let .staff(privateNote):
            CommunityModerationStatusBody(
                status: "rejected", reason: nil, reasonCode: "staff_rejected", privateNote: privateNote
            )
        case let .moderator(reason, reviewVersion):
            CommunityModerationStatusBody(status: "rejected", reason: reason, reviewVersion: reviewVersion)
        }
        return Endpoint(
            .PATCH,
            path: "/api/v1/communities/\(pathSegment(idOrSlug))/posts/\(pathSegment(postId))",
            body: body
        )
    }

    /// The server requires a reason code from platform staff and ignores it from everyone else.
    static func unpublishCommunityPostReview(idOrSlug: String, postId: String) -> Endpoint {
        Endpoint(
            .PATCH,
            path: "/api/v1/communities/\(pathSegment(idOrSlug))/posts/\(pathSegment(postId))",
            body: CommunityModerationStatusBody(status: "unpublished", reason: nil, reasonCode: "staff_unpublished")
        )
    }
}
