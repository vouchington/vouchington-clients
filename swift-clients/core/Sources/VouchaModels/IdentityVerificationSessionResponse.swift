/// Short-lived external destination for a member who already has a pending identity check.
public struct IdentityVerificationSessionResponse: Codable, Sendable {
    public let url: String
}
