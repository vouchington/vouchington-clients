import Foundation

public struct MemberMCPOAuthTokens: Codable, Sendable {
    private static let receivedAtKey = CodingUserInfoKey(rawValue: "VouchaAPI.memberMCPOAuthReceivedAt")

    static func decodeGrant(_ data: Data, receivedAt: Date) throws -> Self {
        let decoder = JSONDecoder()
        if let receivedAtKey { decoder.userInfo[receivedAtKey] = receivedAt }
        return try decoder.decode(Self.self, from: data)
    }

    public let accessToken: String
    public let refreshToken: String
    public let expiresIn: Int
    public let scope: String
    public let tokenType: String
    /// Persisted with the rotating tokens so an app restart retains the expiry boundary.
    public let acquiredAt: Date

    public init(
        accessToken: String,
        refreshToken: String,
        expiresIn: Int,
        scope: String,
        tokenType: String,
        acquiredAt: Date = Date()
    ) {
        self.accessToken = accessToken
        self.refreshToken = refreshToken
        self.expiresIn = expiresIn
        self.scope = scope
        self.tokenType = tokenType
        self.acquiredAt = acquiredAt
    }

    enum CodingKeys: String, CodingKey {
        case accessToken = "access_token"
        case refreshToken = "refresh_token"
        case expiresIn = "expires_in"
        case scope
        case tokenType = "token_type"
        case acquiredAt = "acquired_at"
    }

    public init(from decoder: Decoder) throws {
        let values = try decoder.container(keyedBy: CodingKeys.self)
        let receivedAt = Self.receivedAtKey.flatMap { decoder.userInfo[$0] as? Date }
        try self.init(
            accessToken: values.decode(String.self, forKey: .accessToken),
            refreshToken: values.decode(String.self, forKey: .refreshToken),
            expiresIn: values.decode(Int.self, forKey: .expiresIn),
            scope: values.decode(String.self, forKey: .scope),
            tokenType: values.decode(String.self, forKey: .tokenType),
            acquiredAt: values.decodeIfPresent(Date.self, forKey: .acquiredAt) ?? receivedAt ?? Date()
        )
    }
}

/// One member's credentials for one OAuth issuer, resource, and native client.
public struct MemberMCPOAuthTokenScope: Codable, Hashable, Sendable {
    public let accountId: String
    public let issuerIdentifier: String
    public let resource: URL
    public let clientId: URL

    public init(accountId: String, issuerIdentifier: String, resource: URL, clientId: URL) {
        self.accountId = accountId
        self.issuerIdentifier = issuerIdentifier
        self.resource = resource
        self.clientId = clientId
    }
}

/// Platform adapters must persist this through Keychain (Apple) or the user's Windows credential store.
public protocol MemberMCPOAuthTokenStore: Sendable {
    func load(scope: MemberMCPOAuthTokenScope) async throws -> MemberMCPOAuthTokens?
    func save(_ tokens: MemberMCPOAuthTokens, scope: MemberMCPOAuthTokenScope) async throws
    func clear(scope: MemberMCPOAuthTokenScope) async throws
}

/// Removes every credential owned by one member when issuer discovery is unavailable at sign-out.
public protocol MemberMCPOAuthAccountClearing: Sendable {
    func clearAccount(_ accountId: String) async throws
    /// Removes all of the member's local credentials before returning any grants for best-effort revocation.
    func takeAccount(_ accountId: String) async throws -> [MemberMCPOAuthStoredGrant]
}

public struct MemberMCPOAuthStoredGrant: Sendable {
    public let scope: MemberMCPOAuthTokenScope
    public let tokens: MemberMCPOAuthTokens

    public init(scope: MemberMCPOAuthTokenScope, tokens: MemberMCPOAuthTokens) {
        self.scope = scope
        self.tokens = tokens
    }
}

public extension MemberMCPOAuthAccountClearing {
    func takeAccount(_ accountId: String) async throws -> [MemberMCPOAuthStoredGrant] {
        try await clearAccount(accountId)
        return []
    }
}
