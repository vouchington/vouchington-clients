private struct MFAPasskeyBody<Response: Encodable & Sendable>: Encodable {
    let loginAttemptId: String
    let response: Response

    private enum CodingKeys: String, CodingKey {
        case loginAttemptId = "login_attempt_id"
        case response
    }
}

public extension Endpoint {
    static func mfaPasskeyOptions(loginAttemptId: String) -> Endpoint {
        Endpoint(
            .POST,
            path: "/api/v1/auth/mfa/passkeys/authentication/options",
            body: ["login_attempt_id": loginAttemptId]
        )
    }

    static func verifyMFAPasskey(loginAttemptId: String, response: some Encodable & Sendable) -> Endpoint {
        Endpoint(
            .POST,
            path: "/api/v1/auth/mfa/passkeys/authentication/verification",
            body: MFAPasskeyBody(loginAttemptId: loginAttemptId, response: response),
            bodyKeyEncodingStrategy: .useDefaultKeys
        )
    }
}
