/// Implemented by a configured native provider SDK. Each call must acquire a new nonce-bound assertion
/// and throw `CancellationError` when the user dismisses the provider's UI.
public protocol FreshProviderAssertion: Sendable {
    func assertion(nonce: String) async throws -> String
}
