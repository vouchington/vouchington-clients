import Foundation
#if canImport(FoundationNetworking)
    import FoundationNetworking
#endif
@testable import VouchaAPI
@testable import VouchaAuth
@testable import VouchaCore
@testable import VouchaModels
import XCTest

@MainActor
final class SessionStaffMfaRequiredTests: XCTestCase {
    func testOnlyATrueFieldOnTheSignedInAccountRequiresMfa() async throws {
        let cases: [(Bool?, Bool)] = [(true, true), (false, false), (nil, false)]
        for (field, expected) in cases {
            let fixture = try setup()
            defer { SessionRecoveryProtocol.remove(fixture.host) }
            let member = try identity(id: "member", staffMfaRequired: field, roles: ["user"])
            fixture.transport.handler = { request, _ in
                request.url!.path == "/api/v1/session"
                    ? SessionRecoveryTransport.tokens("renewed")
                    : .init(status: 200, body: member.data)
            }
            XCTAssertFalse(fixture.manager.staffMfaRequired, "Nothing is known before the load")

            await fixture.manager.refresh()

            XCTAssertEqual(fixture.manager.staffMfaRequired, expected, "field \(String(describing: field))")
        }
    }

    func testSecondFactorSignInAndAccountSwitchClearTheRequirement() throws {
        let fixture = try setup()
        defer { SessionRecoveryProtocol.remove(fixture.host) }

        try fixture.manager.synchronize(with: identity(id: "staff", staffMfaRequired: true).user)
        try fixture.manager.synchronize(with: identity(id: "staff", staffMfaRequired: nil).user)
        XCTAssertFalse(fixture.manager.staffMfaRequired)

        try fixture.manager.synchronize(with: identity(id: "staff", staffMfaRequired: true).user)
        try fixture.manager.synchronize(with: identity(id: "member", staffMfaRequired: nil).user)
        XCTAssertFalse(fixture.manager.staffMfaRequired)
    }

    func testSignOutClearsTheRequirement() async throws {
        let fixture = try setup()
        defer { SessionRecoveryProtocol.remove(fixture.host) }
        try fixture.manager.synchronize(with: identity(id: "staff", staffMfaRequired: true).user)
        fixture.transport.handler = { _, _ in SessionRecoveryTransport.empty }

        await fixture.manager.signOut()

        XCTAssertFalse(fixture.manager.staffMfaRequired)
    }

    func testLateResponseForAnEarlierAccountDoesNotRequireMfaOfTheNextOne() async throws {
        let fixture = try setup()
        defer { SessionRecoveryProtocol.remove(fixture.host) }
        let earlier = try identity(id: "staff", staffMfaRequired: true)
        let next = try identity(id: "member", staffMfaRequired: nil)
        let identityEntered = expectation(description: "earlier identity GET pending")
        fixture.transport.handler = { request, _ in
            if request.url!.path == "/api/v1/session" { return SessionRecoveryTransport.tokens("renewed") }
            identityEntered.fulfill()
            return nil
        }
        let refresh = Task { await fixture.manager.refresh() }
        await fulfillment(of: [identityEntered], timeout: 5)

        fixture.manager.synchronize(with: next.user)
        fixture.transport.release(.init(status: 200, body: earlier.data), path: "/api/v1/my/identity")
        _ = await refresh.value

        XCTAssertEqual(fixture.manager.currentUserId, "member")
        XCTAssertFalse(fixture.manager.staffMfaRequired)
    }

    private func identity(
        id: String,
        staffMfaRequired: Bool?,
        roles: [String] = []
    ) throws -> (user: PrivateUser, data: Data) {
        var envelope = try XCTUnwrap(JSONSerialization.jsonObject(
            with: ApiFixtureLoader.data("swift.my.identity.default")
        ) as? [String: Any])
        var identity = try XCTUnwrap(envelope["identity"] as? [String: Any])
        identity["id"] = id
        identity["roles"] = roles
        identity["staff_mfa_required"] = staffMfaRequired
        envelope["identity"] = identity
        let data = try JSONSerialization.data(withJSONObject: envelope)
        struct Envelope: Decodable { let identity: PrivateUser }
        return try (APIClient.makeDecoder().decode(Envelope.self, from: data).identity, data)
    }

    private func setup() throws -> Fixture {
        let host = "staff-mfa-\(UUID().uuidString.lowercased()).test"
        let configuration = URLSessionConfiguration.ephemeral
        let jar = try XCTUnwrap(configuration.httpCookieStorage)
        for (name, value) in [("dt", "d-original"), ("st", "s-original")] {
            try jar.setCookie(XCTUnwrap(HTTPCookie(properties: [
                .domain: host, .path: "/", .name: name, .value: value
            ])))
        }
        let transport = SessionRecoveryTransport()
        SessionRecoveryProtocol.register(transport, host: host)
        let client = try APIClient(
            config: AppConfig(baseURL: XCTUnwrap(URL(string: "http://\(host)"))), cookieStorage: jar,
            protocolClasses: [SessionRecoveryProtocol.self], bootstrapSession: true, sessionConfiguration: configuration
        )
        return Fixture(manager: SessionManager(client: client), host: host, transport: transport)
    }

    private struct Fixture {
        let manager: SessionManager
        let host: String
        let transport: SessionRecoveryTransport
    }
}
