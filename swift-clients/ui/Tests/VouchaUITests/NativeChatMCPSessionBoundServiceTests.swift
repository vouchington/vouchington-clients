import Foundation
import VouchaAPI
import VouchaCore
@testable import VouchaFeatures
import VouchaModels
import XCTest

@MainActor
final class NativeChatMCPSessionBoundServiceTests: XCTestCase {
    private let site = URL(string: "https://example.test")!

    private func makeService(
        account: @escaping @MainActor () -> String? = { "member-a" },
        cleanedAccounts: CleanedAccounts = CleanedAccounts(),
        remoteCloseTimeout: TimeInterval = 5,
        apiClient: APIClient? = nil,
        prepareSession: (@MainActor (UInt64) async -> Void)? = nil
    ) -> NativeChatMCPSessionBoundService {
        NativeChatMCPSessionBoundService(
            siteOrigin: site, app: .macos, apiClient: apiClient ?? makeClient(), currentAccountId: account,
            prepareSession: prepareSession,
            legacyGrantCleanup: { cleanedAccounts.record($0) },
            protocolClasses: [SessionBoundMCPURLProtocol.self],
            remoteCloseTimeout: remoteCloseTimeout
        )
    }

    private func makeClient() -> APIClient {
        let storage = URLSessionConfiguration.ephemeral.httpCookieStorage ?? HTTPCookieStorage()
        for (name, value) in [("dt", "device-secret"), ("st", "session-secret")] {
            if let cookie = HTTPCookie(properties: [
                .name: name, .value: value, .domain: "example.test", .path: "/", .secure: "TRUE"
            ]) { storage.setCookie(cookie) }
        }
        return APIClient(
            config: AppConfig(baseURL: site, turnstileSiteKey: "key"),
            cookieStorage: storage,
            protocolClasses: [SessionBoundMCPURLProtocol.self]
        )
    }

    final class CleanedAccounts: @unchecked Sendable {
        private let lock = NSLock()
        private var accounts: [String] = []

        func record(_ account: String) {
            lock.lock()
            accounts.append(account)
            lock.unlock()
        }

        var all: [String] {
            lock.lock()
            defer { lock.unlock() }
            return accounts
        }
    }

    private func toolNames(_ catalog: DecodedJSONValue) -> [String] {
        guard case let .object(result) = catalog, case let .array(tools)? = result["tools"] else { return [] }
        return tools.compactMap {
            if case let .object(tool) = $0, case let .string(name)? = tool["name"] { name } else { nil }
        }
    }

    func testConnectMintsOnceAndPublishesTheServerCatalogWithoutOAuthOrBrowser() async throws {
        SessionBoundMCPURLProtocol.reset()
        let service = makeService()

        let catalog = try await service.connect(accountId: "member-a")

        XCTAssertEqual(toolNames(catalog), ["server_tool"])
        XCTAssertEqual(SessionBoundMCPURLProtocol.mintCount, 1)
        let mintCookie = try XCTUnwrap(SessionBoundMCPURLProtocol.mintCookieHeaders.first)
        XCTAssertTrue(mintCookie.contains("dt=device-secret"))
        XCTAssertTrue(mintCookie.contains("st=session-secret"))
        XCTAssertTrue(SessionBoundMCPURLProtocol.mcpBearers.allSatisfy { $0 == "Bearer token-1" })
        XCTAssertFalse(SessionBoundMCPURLProtocol.paths.contains { $0.contains(".well-known") })
    }

    func testRejectedBearerMintsOnceMoreThenTheCallSucceeds() async throws {
        SessionBoundMCPURLProtocol.reset(rejecting: ["Bearer token-1"])
        let service = makeService()

        _ = try await service.connect(accountId: "member-a")

        XCTAssertEqual(SessionBoundMCPURLProtocol.mintCount, 2)
        XCTAssertEqual(SessionBoundMCPURLProtocol.mcpBearers.last, "Bearer token-2")
    }

    func testSecondRejectionIsNotAuthorizedInsteadOfLooping() async throws {
        SessionBoundMCPURLProtocol.reset(rejecting: ["Bearer token-1", "Bearer token-2"])
        let service = makeService()

        do {
            _ = try await service.connect(accountId: "member-a")
            XCTFail("Expected the second rejection to surface")
        } catch MemberMCPTokenManager.Failure.notAuthorized {}
        XCTAssertEqual(SessionBoundMCPURLProtocol.mintCount, 2)
    }

    func testToolCallsUseTheMintedTokenAndRefuseAnotherAccount() async throws {
        SessionBoundMCPURLProtocol.reset()
        let service = makeService()
        _ = try await service.connect(accountId: "member-a")

        _ = try await service.callTool(accountId: "member-a", name: "server_tool", arguments: [:])

        XCTAssertEqual(SessionBoundMCPURLProtocol.mcpBearers.last, "Bearer token-1")
        do {
            _ = try await service.connect(accountId: "member-b")
            XCTFail("A live member context must not serve another account")
        } catch NativeChatMCPSessionBoundService.Failure.accountMismatch {}
    }

    func testAccountChangeBeforeMintDiscardsTheToken() async throws {
        SessionBoundMCPURLProtocol.reset()
        let service = makeService(account: { "member-b" })

        do {
            _ = try await service.connect(accountId: "member-a")
            XCTFail("A token for another session account must not be used")
        } catch MemberMCPTokenManager.Failure.notAuthorized {}
        XCTAssertTrue(SessionBoundMCPURLProtocol.mcpBearers.isEmpty)
    }

    func testSessionReplacementAfterEpochCheckPreventsMintForTheNewSession() async throws {
        SessionBoundMCPURLProtocol.reset()
        let client = makeClient()
        let originalEpoch = client.sessionEpoch
        var accountReads = 0
        let service = makeService(account: {
            accountReads += 1
            // Model a cookie replacement after connect's final epoch check.
            if accountReads == 2 { client.fenceSessionRequests() }
            return "member-a"
        }, apiClient: client)

        do {
            _ = try await service.connect(accountId: "member-a")
            XCTFail("The superseded connection must not mint against the replacement session")
        } catch MemberMCPTokenManager.Failure.notAuthorized {}

        XCTAssertNotEqual(client.sessionEpoch, originalEpoch)
        XCTAssertTrue(SessionBoundMCPURLProtocol.paths.isEmpty)
    }

    func testDisconnectClosesWithTheLiveTokenNeverMintsAndRunsLegacyCleanup() async throws {
        SessionBoundMCPURLProtocol.reset()
        let cleaned = CleanedAccounts()
        let service = makeService(cleanedAccounts: cleaned)
        _ = try await service.connect(accountId: "member-a")

        try await service.disconnect(accountId: "member-a")
        await service.remoteClose?.value

        XCTAssertEqual(SessionBoundMCPURLProtocol.mintCount, 1)
        XCTAssertEqual(SessionBoundMCPURLProtocol.paths.last, "DELETE /api/v1/mcp")
        XCTAssertEqual(SessionBoundMCPURLProtocol.mcpBearers.last, "Bearer token-1")
        XCTAssertEqual(cleaned.all, ["member-a"])
        do {
            _ = try await service.callTool(accountId: "member-a", name: "server_tool", arguments: [:])
            XCTFail("A disconnected account must not call tools")
        } catch NativeChatMCPSessionBoundService.Failure.accountMismatch {}
    }

    func testSignInConnectsTheAgentSessionAutomaticallyAndSignOutClearsIt() async throws {
        SessionBoundMCPURLProtocol.reset()
        let cleaned = CleanedAccounts()
        let session = NativeChatMCPAgentSession(service: makeService(cleanedAccounts: cleaned))

        try await session.connectForSession(accountId: "member-a", epoch: 0)

        XCTAssertEqual(session.status, .connected)
        XCTAssertEqual(session.toolCatalog.map(toolNames), ["server_tool"])
        try await session.prepareForSignOut(accountId: "member-a")
        XCTAssertNil(session.toolCatalog)
        XCTAssertEqual(session.status, .disconnected)
        XCTAssertEqual(cleaned.all, ["member-a"])
    }

    func testNewSessionForSameMemberReplacesTheBearerAndServerCatalog() async throws {
        SessionBoundMCPURLProtocol.reset()
        let client = makeClient()
        let service = makeService(apiClient: client)
        let session = NativeChatMCPAgentSession(service: service)
        try await session.connectForSession(accountId: "member-a", epoch: client.sessionEpoch)
        let original = try XCTUnwrap(session.connectedSnapshot())
        let originalPostCount = SessionBoundMCPURLProtocol.mcpPostBearers.count

        client.fenceSessionRequests()
        SessionBoundMCPURLProtocol.setCatalogTool("new_server_tool")
        try await session.connectForSession(accountId: "member-a", epoch: client.sessionEpoch)
        await service.remoteClose?.value

        XCTAssertFalse(session.isCurrent(original))
        XCTAssertEqual(session.toolCatalog.map(toolNames), ["new_server_tool"])
        XCTAssertEqual(SessionBoundMCPURLProtocol.mintCount, 2)
        let replacementBearers = SessionBoundMCPURLProtocol.mcpPostBearers.dropFirst(originalPostCount)
        XCTAssertFalse(replacementBearers.isEmpty)
        XCTAssertTrue(replacementBearers.allSatisfy { $0 == "Bearer token-2" })
    }

    func testAttestationThatReplacesTheSessionDefersMintUntilIdentityIsRepublished() async throws {
        SessionBoundMCPURLProtocol.reset()
        let client = makeClient()
        let originalEpoch = client.sessionEpoch
        let service = makeService(apiClient: client, prepareSession: { epoch in
            if epoch == originalEpoch { client.fenceSessionRequests() }
        })
        let session = NativeChatMCPAgentSession(service: service)

        do {
            try await session.connectForSession(accountId: "member-a", epoch: originalEpoch)
            XCTFail("A connection for superseded credentials must be discarded")
        } catch is CancellationError {}
        XCTAssertTrue(SessionBoundMCPURLProtocol.paths.isEmpty)

        try await session.connectForSession(accountId: "member-a", epoch: client.sessionEpoch)
        XCTAssertEqual(session.status, .connected)
        XCTAssertEqual(SessionBoundMCPURLProtocol.mintCount, 1)
    }

    func testStalledRemoteCloseDoesNotBlockDisconnectAndIsBounded() async throws {
        SessionBoundMCPURLProtocol.reset(stallingDeletes: true)
        let cleaned = CleanedAccounts()
        let service = makeService(cleanedAccounts: cleaned, remoteCloseTimeout: 0.3)
        _ = try await service.connect(accountId: "member-a")

        let started = Date()
        try await service.disconnect(accountId: "member-a")

        XCTAssertLessThan(Date().timeIntervalSince(started), 0.25, "disconnect must not wait for the DELETE")
        XCTAssertEqual(cleaned.all, ["member-a"])
        do {
            _ = try await service.callTool(accountId: "member-a", name: "server_tool", arguments: [:])
            XCTFail("A disconnected account must not call tools")
        } catch NativeChatMCPSessionBoundService.Failure.accountMismatch {}
        let close = try XCTUnwrap(service.remoteClose)
        await close.value
        XCTAssertGreaterThanOrEqual(Date().timeIntervalSince(started), 0.3)
        XCTAssertEqual(SessionBoundMCPURLProtocol.paths.last, "DELETE /api/v1/mcp")
        XCTAssertEqual(SessionBoundMCPURLProtocol.mintCount, 1)
    }
}
