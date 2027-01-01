import Foundation
#if canImport(FoundationNetworking)
    import FoundationNetworking
#endif

/// The server's deadline for another second-step sign-in attempt. Never retries the request.
public struct MFAChallengeRateLimit: Error {
    public let retryAt: Date

    static func check(_ response: HTTPURLResponse, path: String?, now: () -> Date) throws {
        guard response.statusCode == 429, let path, [
            "/api/v1/auth/mfa/totp/verification",
            "/api/v1/auth/mfa/passkeys/authentication/options",
            "/api/v1/auth/mfa/passkeys/authentication/verification"
        ].contains(path), let deadline = response.retryDeadline(now: now) else { return }
        throw Self(retryAt: deadline)
    }
}

extension HTTPURLResponse {
    func retryDeadline(now: () -> Date) -> Date? {
        guard let value = value(forHTTPHeaderField: "Retry-After")?
            .trimmingCharacters(in: .whitespaces) else { return nil }
        let received = now()
        if let seconds = Int(value), seconds > 0, value.utf8.allSatisfy({ (48 ... 57).contains($0) }) {
            let deadline = received.addingTimeInterval(TimeInterval(seconds))
            guard deadline <= Date.distantFuture else { return nil }
            return deadline
        }

        let formatter = DateFormatter()
        formatter.locale = Locale(identifier: "en_US_POSIX")
        formatter.timeZone = TimeZone(secondsFromGMT: 0)
        formatter.dateFormat = "EEE, dd MMM yyyy HH:mm:ss 'GMT'"
        guard let deadline = formatter.date(from: value), deadline > received,
              formatter.string(from: deadline) == value else { return nil }
        return deadline
    }
}
