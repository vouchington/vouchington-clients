import Foundation
import VouchaModels

private struct CommunityModerationStatusBody: Encodable {
    let status: String
    let reason: String?
    var reasonCode: String?
    var privateNote: String?
}

public extension Endpoint {
    /// `reasonCode` is required from platform staff, whose review overrides the community's.
    static func approveCommunityPostReview(
        idOrSlug: String,
        postId: String,
        reasonCode: String? = nil
    ) -> Endpoint {
        Endpoint(
            .PATCH,
            path: "/api/v1/communities/\(pathSegment(idOrSlug))/posts/\(pathSegment(postId))",
            body: CommunityModerationStatusBody(status: "approved", reason: nil, reasonCode: reasonCode)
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

    static func unpublishCommunityPostReview(idOrSlug: String, postId: String) -> Endpoint {
        Endpoint(
            .PATCH,
            path: "/api/v1/communities/\(pathSegment(idOrSlug))/posts/\(pathSegment(postId))",
            body: CommunityModerationStatusBody(status: "unpublished", reason: nil)
        )
    }
}
