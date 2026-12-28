import VouchaModels

struct NativeSessionIdentity: Codable, Equatable {
    let did: String
    let sid: String
    let uid: String
}

struct NativeLoginUser: Codable, Equatable {
    let entityType: String
    let id: String
    let emailAddress: String?
    let accountType: AccountType?
    let roles: [String]

    private enum CodingKeys: String, CodingKey {
        case entityType = "__entityType"
        case id, emailAddress, accountType, roles
    }

    func encode(to encoder: any Encoder) throws {
        var container = encoder.container(keyedBy: CodingKeys.self)
        try container.encode(entityType, forKey: .entityType)
        try container.encode(id, forKey: .id)
        try container.encode(emailAddress, forKey: .emailAddress)
        try container.encode(accountType, forKey: .accountType)
        try container.encode(roles, forKey: .roles)
    }
}

/// Body-token result of `POST /api/v1/auth/native/email-address/login` when sign-in completes.
struct NativeEmailLoginAuthenticatedResponse: Codable, Equatable {
    let did: String
    let sid: String
    let uid: String
    let deviceToken: NativeSessionToken
    let sessionToken: NativeSessionToken
    let session: NativeSessionIdentity
    let user: NativeLoginUser

    private enum CodingKeys: String, CodingKey {
        case did, sid, uid, session, user
        case deviceToken = "dt"
        case sessionToken = "st"
    }
}

/// Result of the same route when the account must complete multi-factor verification.
struct NativeEmailLoginMFAResponse: Codable, Equatable {
    let loginAttemptId: String
    let mfaRequired: Bool
}
