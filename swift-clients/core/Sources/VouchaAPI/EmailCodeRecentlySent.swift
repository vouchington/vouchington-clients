import Foundation
#if !canImport(Darwin)
    import FoundationNetworking
#endif

/// A send request that landed inside the server's resend interval: a code was already sent.
public struct EmailCodeRecentlySent: Error, Equatable, Sendable {
    /// Whole seconds from `Retry-After`; nil when the header is missing or malformed.
    public let retryAfterSeconds: Int?

    static let code = "email_code_recently_sent"

    static func check(response: HTTPURLResponse, code: String?) throws {
        guard response.statusCode == 429, code == Self.code else { return }
        throw Self(response: response)
    }

    private init(response: HTTPURLResponse) {
        retryAfterSeconds = response.value(forHTTPHeaderField: "Retry-After")
            .flatMap { Int($0.trimmingCharacters(in: .whitespaces)) }
    }
}
