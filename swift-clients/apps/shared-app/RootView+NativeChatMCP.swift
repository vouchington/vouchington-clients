import VouchaFeatures

extension RootView {
    struct NativeChatMCPIdentity: Equatable {
        let accountId: String
        let epoch: UInt64
    }

    var nativeChatMCPIdentity: NativeChatMCPIdentity? {
        let session = viewModelFactory.sessionManager
        guard let accountId = session.currentUserId, let epoch = session.publishedSessionEpoch else { return nil }
        return NativeChatMCPIdentity(accountId: accountId, epoch: epoch)
    }

    func connectNativeChatMCP(for identity: NativeChatMCPIdentity?) async {
        guard identity == nativeChatMCPIdentity else { return }
        try? await viewModelFactory.nativeChatMCPSession?.connectForSession(
            accountId: identity?.accountId, epoch: identity?.epoch
        )
    }
}
