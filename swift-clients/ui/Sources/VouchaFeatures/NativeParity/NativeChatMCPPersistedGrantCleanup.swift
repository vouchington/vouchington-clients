import Foundation
import VouchaAPI

@MainActor
enum NativeChatMCPPersistedGrantCleanup {
    struct Input {
        let accountId: String
        let siteOrigin: URL
        let app: MemberMCPApp
        let discovery: MemberMCPOAuthDiscovery
        let tokenStore: any MemberMCPOAuthAccountClearing
        let protocolClasses: [AnyClass]?
    }

    @discardableResult
    static func signOut(_ input: Input) async throws -> Task<Void, Never>? {
        let grants = try await input.tokenStore.takeAccount(input.accountId)
        return NativeChatMCPRemoteGrantCleanup.start(.init(
            grants: grants, accountId: input.accountId, siteOrigin: input.siteOrigin,
            app: input.app, discovery: input.discovery, protocolClasses: input.protocolClasses
        ))
    }
}
