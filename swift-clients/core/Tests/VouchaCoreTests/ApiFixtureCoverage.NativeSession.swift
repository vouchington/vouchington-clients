import Foundation
@testable import VouchaAPI
import VouchaModels
import XCTest

let nativeSessionFixtureCoverage: [RegisteredFixture] = nativeSessionBaseFixtureCoverage + nativeReAuthFixtureCoverage
    + signInFactorFixtures

private let nativeSessionBaseFixtureCoverage: [RegisteredFixture] = [
    RegisteredFixture(id: "native.auth.email-address.tokens") {
        try assertFixtureCoversDTO($0, as: NativeEmailTokenResponse.self)
    },
    RegisteredFixture(id: "native.auth.email-address.tokens.recently-sent", run: assertRecentlySentFixture),
    RegisteredFixture(id: "native.auth.email-address.login.authenticated") {
        try assertFixtureCoversDTO($0, as: NativeEmailLoginAuthenticatedResponse.self)
    },
    RegisteredFixture(id: "native.auth.email-address.login.mfa") {
        try assertFixtureCoversDTO($0, as: NativeEmailLoginMFAResponse.self)
    },
    RegisteredFixture(id: "native.oauth.session-mcp-token.ios") {
        try assertFixtureCoversDTO($0, as: NativeSessionMCPTokenResponse.self)
    }
]

/// Both resend refusals are error bodies: the client keys on `code` and renders its own copy.
func assertRecentlySentFixture(_ id: String) throws {
    let data = ApiFixtureLoader.data(id)
    let payload = try APIClient.makeDecoder().decode(APIErrorPayload.self, from: data)
    XCTAssertEqual(payload.code, EmailCodeRecentlySent.code)
    XCTAssertEqual(JsonKeyPaths.extract(data), Set(["code", "message"]))
}
