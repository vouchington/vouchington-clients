import Foundation

public struct NativeEmailTokenResponse: Codable, Equatable, Sendable {
    public let emailAddress: String?
    public let resendAfterSeconds: Int?
}

public struct NativeSessionTokenPayload: Codable, Equatable, Sendable {
    public let did: String
    public let sid: String?
    public let uid: String?
}

public struct NativeSessionToken: Codable, Equatable, Sendable {
    public let token: String
    public let payload: NativeSessionTokenPayload
}

/// Result of `POST /api/v1/oauth/native-session-tokens`.
public struct NativeSessionMCPTokenResponse: Codable, Equatable, Sendable {
    public let accessToken: String
    public let expiresIn: Int
    public let resource: String
    public let scope: String
    public let tokenType: String
}
