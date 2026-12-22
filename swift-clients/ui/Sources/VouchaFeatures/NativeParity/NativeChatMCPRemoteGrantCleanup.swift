import Foundation
import VouchaAPI

/// Local Keychain removal has already completed before any of these optional network calls start.
/// Only grants matching the current discovered issuer/client are remotely revoked. Historical
/// scopes are deleted locally; their former authorization metadata is not retained or guessed.
@MainActor
enum NativeChatMCPRemoteGrantCleanup {
    struct Input {
        let grants: [MemberMCPOAuthStoredGrant]
        let accountId: String
        let siteOrigin: URL
        let app: MemberMCPApp
        let discovery: MemberMCPOAuthDiscovery
        let protocolClasses: [AnyClass]?
    }

    static func start(_ input: Input) -> Task<Void, Never>? {
        guard !input.grants.isEmpty else { return nil }
        return Task {
            guard let metadata = try? await input.discovery.discover() else { return }
            let clientId = MemberMCPClient.clientID(siteOrigin: input.siteOrigin, app: input.app)
            let resource = MemberMCPClient.resourceURL(siteOrigin: input.siteOrigin)
            let currentScope = MemberMCPOAuthTokenScope(
                accountId: input.accountId, issuerIdentifier: metadata.issuerIdentifier,
                resource: resource, clientId: clientId
            )
            guard let tokenClient = try? MemberMCPOAuthTokenClient(
                metadata: metadata, clientId: clientId, resource: resource,
                protocolClasses: input.protocolClasses
            ) else { return }
            await withTaskGroup(of: Void.self) { group in
                for grant in input.grants where grant.scope == currentScope {
                    group.addTask { try? await tokenClient.revoke(grant.tokens.refreshToken) }
                }
            }
        }
    }
}
