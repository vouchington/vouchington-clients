import Foundation

private struct CommunityModerationStatusBody: Encodable {
    let status: String
    let reason: String?
    var reasonCode: String?
    var privateNote: String?
    var reviewVersion: String?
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

    /// A platform override keeps only `privateNote`, so staff send the reason there too.
    static func rejectCommunityPostReview(
        idOrSlug: String,
        postId: String,
        rejectionReason: String,
        reasonCode: String? = nil,
        privateNote: String? = nil
    ) -> Endpoint {
        Endpoint(
            .PATCH,
            path: "/api/v1/communities/\(pathSegment(idOrSlug))/posts/\(pathSegment(postId))",
            body: CommunityModerationStatusBody(
                status: "rejected",
                reason: rejectionReason,
                reasonCode: reasonCode,
                privateNote: privateNote
            )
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
