import Foundation
#if !canImport(Darwin)
    import FoundationNetworking
#endif

/// An opaque snapshot used only to reject account confirmation after a cookie context change.
public struct AccountConfirmationContext: Equatable, Sendable {
    // periphery:ignore - compared only through the synthesized Equatable conformance
    let device: String
    // periphery:ignore - compared only through the synthesized Equatable conformance
    let session: String
}

public extension APIClient {
    /// Readable without waiting for the client, so a caller captures it before anything can change it.
    nonisolated func accountConfirmationContext() -> AccountConfirmationContext? {
        let cookies = cookieStorage.cookies(for: baseURL) ?? []
        guard let device = cookies.first(where: { $0.name == "dt" })?.value,
              let session = cookies.first(where: { $0.name == "st" })?.value,
              !device.isEmpty, !session.isEmpty else { return nil }
        return AccountConfirmationContext(device: device, session: session)
    }

    /// Sends only while the signed-in account is still the one `expectedSessionEpoch` was read for.
    /// Otherwise it throws `CancellationError` without sending.
    func send<T: Decodable>(_ endpoint: Endpoint, expectedSessionEpoch: UInt64) async throws -> T {
        try await ensureSessionBootstrap()
        let (data, response) = try await mutationData(
            for: buildRequest(endpoint), endpoint: endpoint, expectedEpoch: expectedSessionEpoch
        )
        return try decodeResponse(data, response: response, endpointPath: endpoint.path)
    }
}

public enum AccountConfirmationError: Error, Sendable {
    case invalidProof
    case contextChanged
    case unavailableMethod
}
