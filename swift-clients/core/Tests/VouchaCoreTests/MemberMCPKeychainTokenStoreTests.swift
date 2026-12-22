#if canImport(Security)
    import Foundation
    import Security
    @testable import VouchaAPI
    import VouchaTestSupport
    import XCTest

    final class MemberMCPKeychainTokenStoreTests: XCTestCase {
        private func key(for scope: MemberMCPOAuthTokenScope) -> String {
            LegacyMCPGrant.key(
                account: scope.accountId, issuer: scope.issuerIdentifier, resource: scope.resource,
                client: scope.clientId
            )
        }

        private func seed(_ scope: MemberMCPOAuthTokenScope, refreshToken: String) throws {
            var query: [CFString: Any] = [
                kSecClass: kSecClassGenericPassword,
                kSecAttrService: "ai.voucha.member-mcp-oauth",
                kSecAttrAccount: key(for: scope),
                kSecValueData: LegacyMCPGrant.data(refreshToken: refreshToken),
                kSecAttrAccessible: kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly,
                kSecAttrSynchronizable: kCFBooleanFalse as Any
            ]
            #if os(macOS)
                query[kSecUseDataProtectionKeychain] = true
            #endif
            let status = SecItemAdd(query as CFDictionary, nil)
            guard status == errSecSuccess else { throw KeychainMemberMCPOAuthTokenStore.Failure.keychain(status) }
        }

        func testHistoricalKeysDecodeOnlyForTheirAccount() throws {
            for account in ["member", "mémber"] {
                let original = try scope(account: account, issuer: "https://example.test")
                let key = key(for: original)
                XCTAssertEqual(KeychainMemberMCPOAuthTokenStore.scope(for: key, accountId: account), original)
                XCTAssertNil(KeychainMemberMCPOAuthTokenStore.scope(for: key, accountId: account + "-extra"))
                XCTAssertNil(KeychainMemberMCPOAuthTokenStore.scope(for: key + "x", accountId: account))
            }
        }

        func testTakeAccountRemovesHistoricalScopesAndPreservesOtherAccounts() async throws {
            let account = "mcp-test-\(UUID().uuidString.lowercased())"
            let other = "\(account)-other"
            let accountScope = try scope(account: account, issuer: "https://example.test")
            let otherScope = try scope(account: other, issuer: "https://example.test")
            let otherIssuerScope = try scope(account: account, issuer: "https://staging.example.test")
            let otherClientScope = try MemberMCPOAuthTokenScope(
                accountId: account, issuerIdentifier: "https://example.test",
                resource: XCTUnwrap(URL(string: "https://example.test/api/v1/mcp")),
                clientId: XCTUnwrap(URL(string: "https://example.test/api/v1/oauth/native-clients/ios"))
            )
            let store = KeychainMemberMCPOAuthTokenStore()
            addTeardownBlock {
                _ = try? await store.takeAccount(account)
                _ = try? await store.takeAccount(other)
            }
            do {
                try seed(accountScope, refreshToken: "current")
                try seed(otherScope, refreshToken: "retained")
                try seed(otherIssuerScope, refreshToken: "staging")
                try seed(otherClientScope, refreshToken: "ios")
            } catch let KeychainMemberMCPOAuthTokenStore.Failure.keychain(status)
                where status == errSecInteractionNotAllowed || status == errSecMissingEntitlement
                || status == errSecNotAvailable {
                throw XCTSkip("Keychain is unavailable to this test host.")
            }

            let taken = try await store.takeAccount(account)
            XCTAssertEqual(Set(taken.map(\.scope)), Set([accountScope, otherIssuerScope, otherClientScope]))
            XCTAssertEqual(Set(taken.map(\.tokens.refreshToken)), ["current", "staging", "ios"])
            XCTAssertEqual(taken.first?.tokens.acquiredAt, Date(timeIntervalSinceReferenceDate: 12_345))
            let remaining = try await store.takeAccount(account)
            XCTAssertTrue(remaining.isEmpty)
            let retained = try await store.takeAccount(other)
            XCTAssertEqual(retained.map(\.tokens.refreshToken), ["retained"])
        }

        private func scope(account: String, issuer: String) throws -> MemberMCPOAuthTokenScope {
            try MemberMCPOAuthTokenScope(
                accountId: account, issuerIdentifier: issuer,
                resource: XCTUnwrap(URL(string: "\(issuer)/api/v1/mcp")),
                clientId: XCTUnwrap(URL(string: "\(issuer)/api/v1/oauth/native-clients/macos"))
            )
        }
    }
#endif
