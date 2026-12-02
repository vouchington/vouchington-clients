import Foundation
import VouchaAPI
import VouchaAuth
import VouchaCore
import VouchaFeatures

extension ViewModelFactory {
    /// Member chat connects to MCP with a token minted from the native session. The browser
    /// authorization anchor is gone; the Keychain store only clears grants left by earlier builds.
    static func makeNativeChatMCPSession(
        config: AppConfig,
        apiClient: APIClient,
        accessGroup: String?,
        sessionManager: SessionManager,
        appAttestation: AppAttestationService?
    ) -> NativeChatMCPAgentSession? {
        #if targetEnvironment(macCatalyst)
            return nil
        #else
            #if os(iOS)
                let app: MemberMCPApp = .ios
            #else
                let app: MemberMCPApp = .macos
            #endif
            let siteOrigin = config.baseURL
            let tokenStore = KeychainMemberMCPOAuthTokenStore(accessGroup: accessGroup)
            let service = NativeChatMCPSessionBoundService(
                siteOrigin: siteOrigin,
                app: app,
                apiClient: apiClient,
                currentAccountId: { [weak sessionManager] in
                    guard let sessionManager, sessionManager.publishedSessionEpoch == apiClient.sessionEpoch
                    else { return nil }
                    return sessionManager.currentUserId
                },
                prepareSession: { [weak sessionManager] epoch in
                    guard let appAttestation, apiClient.sessionEpoch == epoch else { return }
                    let key = try? await appAttestation.deviceId()
                    guard key != nil, apiClient.sessionEpoch != epoch,
                          sessionManager?.publishedSessionEpoch == epoch else { return }
                    // Registration can replace the cookies. Publish the new identity
                    // before RootView starts an MCP connection for that session.
                    await sessionManager?.refresh()
                },
                legacyGrantCleanup: NativeChatMCPSessionBoundService.legacyGrantCleanup(
                    siteOrigin: siteOrigin, app: app, tokenStore: tokenStore
                )
            )
            return NativeChatMCPAgentSession(service: service)
        #endif
    }
}
