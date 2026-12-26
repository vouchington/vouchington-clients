public struct MembershipCheckoutSessionResponse: Decodable, Sendable {
    public let checkoutSession: Session

    public struct Session: Decodable, Sendable {
        public let id: String
        public let url: String?
    }
}

public struct MembershipPortalSessionResponse: Decodable, Sendable {
    public let portalSession: Session

    public struct Session: Decodable, Sendable {
        public let url: String
    }
}
