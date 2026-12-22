public struct MembershipGrantConflict: Error {
    public struct Details: Decodable, Sendable {
        public let kind: String
        public let grantId: String?
    }

    public let details: Details?
}
