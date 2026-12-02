import VouchaModels

extension APIClient {
    /// Mints against the same cookie session that admitted the MCP connection. The buffered
    /// transport signs the encoded request with the configured App Attest signer.
    func mintNativeSessionMCPToken(
        app: MemberMCPApp, expectedEpoch: UInt64
    ) async throws -> NativeSessionMCPTokenResponse {
        guard sessionEpoch == expectedEpoch else { throw CancellationError() }
        let endpoint = Endpoint.mintNativeSessionMCPToken(app: app)
        try await ensureSessionBootstrap()
        let request = try buildRequest(endpoint)
        // A catalog connection must never launch a browser challenge.
        let (data, response) = try await executeBuffered(
            request, endpoint: endpoint, mayRecover: true, expectedEpoch: expectedEpoch
        )
        return try decodeResponse(data, response: response)
    }
}
