import Foundation
import VouchaAPI
@testable import VouchaFeatures
import VouchaTestSupport
import XCTest

@MainActor
final class NativeChatMCPPersistedGrantCleanupTests: XCTestCase {
    func testSignOutDeletesHistoricalGrantsAndOnlyRevokesCurrentScopeEvenOnFailure() async throws {
        for status in [200, 503] {
            try await checkCleanup(discoveryStatus: 200, revokeStatus: status)
        }
    }

    func testOfflineDiscoveryLeavesLocalCleanupComplete() async throws {
        try await checkCleanup(discoveryStatus: 503, revokeStatus: 200)
    }

    private func checkCleanup(discoveryStatus: Int, revokeStatus: Int) async throws {
        let site = try XCTUnwrap(URL(string: "https://example.test"))
        let resource = MemberMCPClient.resourceURL(siteOrigin: site)
        let client = MemberMCPClient.clientID(siteOrigin: site, app: .macos)
        func grant(
            _ token: String, account: String = "member", issuer: String = "https://example.test",
            oldResource: Bool = false, oldClient: Bool = false
        ) throws -> MemberMCPOAuthStoredGrant {
            let scope = MemberMCPOAuthTokenScope(
                accountId: account, issuerIdentifier: issuer,
                resource: oldResource ? site.appendingPathComponent("old") : resource,
                clientId: oldClient ? site.appendingPathComponent("old-client") : client
            )
            return try .init(
                scope: scope, tokens: JSONDecoder().decode(
                    MemberMCPOAuthTokens.self,
                    from: LegacyMCPGrant.data(refreshToken: token)
                )
            )
        }
        let store = try LegacyGrantStore([
            grant("old-issuer", issuer: "https://old.test"), grant("old-client", oldClient: true),
            grant("old-resource", oldResource: true), grant("current+&="), grant("other", account: "other")
        ])
        GrantProtocol.configure(discoveryStatus: discoveryStatus, revokeStatus: revokeStatus)
        let cleanup = try await NativeChatMCPPersistedGrantCleanup.signOut(.init(
            accountId: "member", siteOrigin: site, app: .macos,
            discovery: MemberMCPOAuthDiscovery(siteOrigin: site, protocolClasses: [GrantProtocol.self]),
            tokenStore: store, protocolClasses: [GrantProtocol.self]
        ))
        let remaining = await store.remaining
        XCTAssertEqual(remaining, ["other"])
        await cleanup?.value
        let requests = GrantProtocol.requests
        XCTAssertTrue(GrantProtocol.removedBeforeDiscovery)
        XCTAssertEqual(requests.first?.url?.path, "/.well-known/oauth-protected-resource/api/v1/mcp")
        if discoveryStatus == 503 {
            XCTAssertEqual(requests.count, 1)
            return
        }
        XCTAssertEqual(requests.count, 3)
        let revoke = try XCTUnwrap(requests.last)
        XCTAssertEqual(revoke.url?.path, "/revoke")
        XCTAssertEqual(revoke.httpMethod, "POST")
        XCTAssertEqual(revoke.httpBody, Data("client_id=\(client.absoluteString)&token=current%2B%26%3D".utf8))
    }
}

private actor LegacyGrantStore: MemberMCPOAuthAccountClearing {
    private var grants: [MemberMCPOAuthStoredGrant]

    init(_ grants: [MemberMCPOAuthStoredGrant]) {
        self.grants = grants
    }

    var remaining: [String] {
        grants.map(\.tokens.refreshToken)
    }

    func takeAccount(_ accountId: String) -> [MemberMCPOAuthStoredGrant] {
        defer {
            grants.removeAll { $0.scope.accountId == accountId }
            GrantProtocol.recordRemoval()
        }
        return grants.filter { $0.scope.accountId == accountId }
    }
}

private final class GrantProtocol: URLProtocol {
    private static let lock = NSLock()
    private static var removedFirst = false
    private static var captured: [URLRequest] = []
    private static var discoveryStatus = 200
    private static var revokeStatus = 200

    static func configure(discoveryStatus: Int, revokeStatus: Int) {
        lock.withLock {
            captured = []
            removedFirst = false
            self.discoveryStatus = discoveryStatus
            self.revokeStatus = revokeStatus
        }
    }

    static func recordRemoval() {
        lock.withLock { removedFirst = captured.isEmpty }
    }

    static var removedBeforeDiscovery: Bool {
        lock.withLock { removedFirst }
    }

    static var requests: [URLRequest] {
        lock.withLock { captured }
    }

    override class func canInit(with _: URLRequest) -> Bool {
        true
    }

    override class func canonicalRequest(for request: URLRequest) -> URLRequest {
        request
    }

    override func startLoading() {
        guard let url = request.url else { return }
        var recorded = request
        recorded.httpBody = URLRequestHTTPBody.data(from: request)
        let status = Self.lock.withLock {
            Self.captured.append(recorded)
            return url.path == "/revoke" ? Self.revokeStatus : Self.discoveryStatus
        }
        let body = switch url.path {
        case "/.well-known/oauth-protected-resource/api/v1/mcp":
            #"{"resource":"https://example.test/api/v1/mcp","authorization_servers":["https://example.test"]}"#
        case "/.well-known/oauth-authorization-server":
            """
            {"issuer":"https://example.test","authorization_endpoint":"https://example.test/auth",
             "token_endpoint":"https://example.test/token","revocation_endpoint":"https://example.test/revoke"}
            """
        default:
            ""
        }
        guard let response = HTTPURLResponse(url: url, statusCode: status, httpVersion: nil, headerFields: nil)
        else { return }
        client?.urlProtocol(self, didReceive: response, cacheStoragePolicy: .notAllowed)
        client?.urlProtocol(self, didLoad: Data(body.utf8))
        client?.urlProtocolDidFinishLoading(self)
    }

    override func stopLoading() {}
}
