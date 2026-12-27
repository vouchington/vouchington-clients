import Foundation

public enum SignInFactorKind: Sendable {
    case passkey
    case authenticator
}

public struct SignInFactor: Identifiable, Codable, Sendable {
    public let id: String
    public let name: String
    public let createdAt: Date
    public let deviceType: String?
    public let isBackedUp: Bool?
    @TolerantNullable public var lastUsedAt: Date?
}

public struct AuthenticatorVerification: Codable, Sendable {
    public let authenticator: SignInFactor
}

/// The manual setup flow never retains the duplicate key in the QR URI.
public struct AuthenticatorSetup: Decodable, Sendable {
    public let authenticator: SignInFactor
    public let secret: String
}
