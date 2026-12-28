import VouchaCore

extension OpenAICompatibleResponsesClient {
    func generateAssistantResponseWithTools(
        request: LocalLLMToolRequest,
        isCurrent: @Sendable () async -> Bool,
        validate: @Sendable (String, String) async throws -> Void = { _, _ in },
        execute: @Sendable (String, String) async throws -> String
    ) async throws -> String? {
        try await generateAssistantResponseWithTools(
            request: request, isCurrent: isCurrent, validate: validate
        ) { call in try await execute(call.name, call.arguments) }
    }
}
