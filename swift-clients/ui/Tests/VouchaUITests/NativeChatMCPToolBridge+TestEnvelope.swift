@testable import VouchaFeatures

extension NativeChatMCPToolBridge {
    func execute(
        name: String, rawArguments: String,
        session: NativeChatMCPAgentSession,
        accountId: String, revision: Int,
        beforeAdmission: (@MainActor () throws -> Void)? = nil,
        onStarted: (@MainActor () -> Void)? = nil
    ) async throws -> String {
        try await executeResult(
            name: name, rawArguments: rawArguments, session: session,
            accountId: accountId, revision: revision,
            beforeAdmission: beforeAdmission, onStarted: onStarted
        ).envelope
    }
}
