import Foundation
import VouchaModels

public struct ClassifierSlotResponse: Codable, Sendable {
    @RequiredNullable public var classifierSlot: CommunityClassifierSlot?
    public let personalEvalsEnabled: Bool?
}

public struct CommunityClassifierSlot: Codable, Sendable {
    public struct Source: Codable, Sendable {
        public let name: String
        public let slug: String
    }

    public let active: Bool
    @RequiredNullable public var blockedReason: String?
    public let canClaim: Bool
    public let canMove: Bool
    public let canRelease: Bool
    public let limit: Int
    public let moveSources: [Source]
    public let owned: Bool
    public let used: Int
}

private struct SlotClaim: Encodable {
    let fromCommunitySlug: String?
}

public extension Endpoint {
    static func communityClassifierSlot(idOrSlug: String) -> Endpoint {
        Endpoint(.GET, path: "/api/v1/communities/\(pathSegment(idOrSlug))/classifier-slot")
    }

    static func claimClassifierSlot(idOrSlug: String, fromCommunitySlug: String? = nil) -> Endpoint {
        Endpoint(
            .PUT,
            path: "/api/v1/communities/\(pathSegment(idOrSlug))/classifier-slot",
            body: SlotClaim(fromCommunitySlug: fromCommunitySlug)
        )
    }

    static func releaseClassifierSlot(idOrSlug: String) -> Endpoint {
        Endpoint(.DELETE, path: "/api/v1/communities/\(pathSegment(idOrSlug))/classifier-slot")
    }
}
