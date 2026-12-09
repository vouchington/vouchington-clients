import Foundation
#if !canImport(Darwin)
    import FoundationNetworking
#endif
import VouchaModels

public struct EmailCodeRecentlySent: Error, Sendable {
    public let retryAfter: Int?
}

extension APIClient {
    func validateEmailCodeSend(response: HTTPURLResponse, code: String?) throws {
        if response.statusCode == 429, code == "email_code_recently_sent" {
            throw EmailCodeRecentlySent(retryAfter: response.value(forHTTPHeaderField: "Retry-After").flatMap(Int.init))
        }
    }
}

public extension APIClient {
    func requestEmailCode(
        email: String,
        turnstileToken: String? = nil,
        uiLocale: String? = nil,
        headers: [String: String] = [:]
    ) async throws -> NativeEmailTokenResponse {
        try await send(.requestNativeEmailOTP(email: email, turnstileToken: turnstileToken, uiLocale: uiLocale)
            .withHeaders(headers))
    }

    func requestReAuthEmailCode() async throws -> NativeEmailTokenResponse {
        try await send(.requestReAuthEmailToken)
    }
}
