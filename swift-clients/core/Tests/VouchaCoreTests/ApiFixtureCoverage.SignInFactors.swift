import Foundation
@testable import VouchaAPI
import VouchaModels
import XCTest

let signInFactorFixtures: [RegisteredFixture] = [
    RegisteredFixture(id: "native.auth.mfa.passkeys.options") {
        let data = ApiFixtureLoader.data($0)
        let result = try makeVouchaDecoder().decode(MFAPasskeyOptionsResponse.self, from: data)
        XCTAssertEqual(
            try JSONSerialization.jsonObject(with: JSONEncoder().encode(result)) as? NSDictionary,
            try JSONSerialization.jsonObject(with: data) as? NSDictionary
        )
    },
    RegisteredFixture(id: "native.auth.mfa.passkeys.verified") {
        try assertFixtureCoversDTO($0, as: MFAPasskeyVerification.self)
    },
    RegisteredFixture(id: "native.auth.mfa.passkeys.rejected") {
        try assertFactorRefusal($0, code: "PASSKEY_VERIFICATION_FAILED")
    },
    RegisteredFixture(id: "native.auth.mfa.passkeys.expired") {
        try assertFactorRefusal($0, code: "LOGIN_ATTEMPT_EXPIRED")
    },
    RegisteredFixture(id: "native.auth.passkeys.registration.options") {
        let data = ApiFixtureLoader.data($0)
        let result = try makeVouchaDecoder().decode(PasskeyRegistrationOptionsResponse.self, from: data)
        // A snake-case round trip would mask accidental changes to the WebAuthn keys.
        XCTAssertEqual(
            try JSONSerialization.jsonObject(with: JSONEncoder().encode(result)) as? NSDictionary,
            try JSONSerialization.jsonObject(with: data) as? NSDictionary
        )
    },
    RegisteredFixture(id: "native.auth.passkeys.registration.verify") {
        try assertFixtureCoversDTO($0, as: PasskeyRegistrationVerification.self)
    },
    RegisteredFixture(id: "native.auth.passkeys.list") {
        try assertFixtureCoversDTO($0, as: Page<SignInFactor>.self)
    },
    RegisteredFixture(id: "native.auth.totp.list") {
        try assertFixtureCoversDTO($0, as: Page<SignInFactor>.self)
    },
    RegisteredFixture(id: "native.auth.totp.setup") {
        // The enrollment secret is intentionally decode-only, and the QR URI is not retained.
        let data = ApiFixtureLoader.data($0)
        let setup = try makeVouchaDecoder().decode(AuthenticatorSetup.self, from: data)
        XCTAssertFalse(setup.secret.isEmpty)
        XCTAssertEqual(setup.authenticator.name, "Fixture")
        XCTAssertEqual(JsonKeyPaths.extract(data), [
            "authenticator", "authenticator.id", "authenticator.name", "authenticator.created_at", "secret", "uri"
        ])
    },
    RegisteredFixture(id: "native.auth.totp.verify") {
        try assertFixtureCoversDTO($0, as: AuthenticatorVerification.self)
    },
    RegisteredFixture(id: "native.auth.passkeys.remove", run: assertNoFactorContent),
    RegisteredFixture(id: "native.auth.totp.remove", run: assertNoFactorContent),
    RegisteredFixture(id: "native.auth.totp.remove.staff") {
        try assertFactorRefusal($0, code: "STAFF_MFA_REQUIRED")
    },
    RegisteredFixture(id: "native.auth.totp.remove.refused") {
        try assertFactorRefusal($0, code: "MFA_REAUTH_REQUIRED")
    }
]

private func assertNoFactorContent(_ id: String) throws {
    let content = try JSONSerialization.jsonObject(with: ApiFixtureLoader.data(id), options: .fragmentsAllowed)
    XCTAssertTrue(content is NSNull)
}

private func assertFactorRefusal(_ id: String, code: String) throws {
    let data = ApiFixtureLoader.data(id)
    let payload = try APIClient.makeDecoder().decode(APIErrorPayload.self, from: data)
    XCTAssertEqual(payload.code, code)
    XCTAssertEqual(JsonKeyPaths.extract(data), ["code", "message"])
}
