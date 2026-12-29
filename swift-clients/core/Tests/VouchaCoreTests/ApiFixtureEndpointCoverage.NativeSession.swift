@testable import VouchaAPI

let nativeSessionFixtureEndpoints: [String: Endpoint] = nativeSessionBaseFixtureEndpoints
    .merging(nativeReAuthFixtureEndpoints) { _, replacement in replacement }

private let mfaAttempt = "00000000-0000-7000-8000-000000000731"
private let mfaVerification = Endpoint.verifyMFAPasskey(loginAttemptId: mfaAttempt, response: ReAuthPasskeyAssertion())

private let nativeSessionBaseFixtureEndpoints: [String: Endpoint] = [
    "native.auth.mfa.passkeys.options": .mfaPasskeyOptions(loginAttemptId: mfaAttempt),
    "native.auth.mfa.passkeys.verified": mfaVerification,
    "native.auth.mfa.passkeys.rejected": mfaVerification,
    "native.auth.mfa.passkeys.expired": mfaVerification,
    "native.auth.passkeys.registration.options": .passkeyRegistrationOptions,
    "native.auth.passkeys.registration.verify": .verifyPasskeyRegistration(
        name: "Device", proof: "fixture-registration-proof", response: RegistrationCredential()
    ),
    "native.auth.email-address.tokens": .requestNativeEmailOTP(email: "fixture@example.test"),
    "native.auth.email-address.tokens.recently-sent": .requestNativeEmailOTP(email: "fixture@example.test"),
    "native.auth.email-address.login.authenticated": .verifyNativeEmailOTP(
        email: "fixture@example.test", code: "ABCDEFGHJK"
    ),
    "native.auth.email-address.login.mfa": .verifyNativeEmailOTP(
        email: "fixture@example.test", code: "ABCDEFGHJK"
    ),
    "native.oauth.session-mcp-token.ios": .mintNativeSessionMCPToken(app: .ios)
]

private struct RegistrationCredential: Encodable {
    struct Attestation: Encodable {
        let attestationObject = "Zml4dHVyZS1hdHRlc3RhdGlvbg"
        let clientDataJSON = "eyJ0eXBlIjoid2ViYXV0aG4uY3JlYXRlIiwiY2hhbGxlbmdlIjoiUWtKQ1FrSkNRa0pDUWtKQ1FrSkNRa0pDUWtKQ1FrSkNRa0pDUWtKQ1FrSSIsIm9yaWdpbiI6Imh0dHBzOi8vdm91Y2hhLmFpIn0"
        let transports = ["internal"]
    }

    let id = "c3ludGhldGljLW5ldy1jcmVkZW50aWFs"
    let rawId = "c3ludGhldGljLW5ldy1jcmVkZW50aWFs"
    let type = "public-key"
    let clientExtensionResults = [String: Bool]()
    let response = Attestation()
}
