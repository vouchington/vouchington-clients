import Foundation
import VouchaCore
#if canImport(FoundationNetworking)
    import FoundationNetworking
#endif

public struct ArticleReadRateLimit: Error {
    public let retryAt: Date?

    static func check(
        _ response: HTTPURLResponse, path: String?, payload: APIErrorPayload?, now: () -> Date
    ) throws {
        guard let path, path.hasPrefix("/api/v1/bookmarks/rss_feed_item/"), path.hasSuffix("/read") else { return }
        var deadline = response.retryDeadline(now: now)
        if deadline == nil, let seconds = payload?.retryAfterSeconds, seconds > 0, seconds <= Int(Int32.max) {
            deadline = now().addingTimeInterval(TimeInterval(seconds))
        }
        if response.statusCode == 429 { throw Self(retryAt: deadline) }
        // Keep authentication challenges on the usual path. Only the dedicated user-facing
        // field is safe to show verbatim, not general API diagnostics.
        guard (400 ..< 500).contains(response.statusCode), response.statusCode != 401 else { return }
        let staff = response.statusCode == 403 && payload?.code == VouchaError.staffMfaRequired
        let text = payload?.userErrorText ?? payload?.nestedUserErrorText
        let message = text?.trimmingCharacters(in: .whitespacesAndNewlines)
        guard staff || message?.isEmpty == false || deadline != nil else { return }
        throw ArticleReadRefusal(staffMfaRequired: staff, userMessage: message, retryAt: deadline)
    }
}

public struct ArticleReadRefusal: Error {
    public let staffMfaRequired: Bool
    public let userMessage: String?
    public let retryAt: Date?
}
