import Foundation
import VouchaAPI
import VouchaModels

/// The outcome of asking the server to email a code. Both cases move the user to code entry.
public struct EmailCodeSendResult: Equatable, Sendable {
    /// How long the server wants the client to wait before another send; nil means no wait.
    public let resendAfterSeconds: Int?
    /// The server refused because a code was already sent inside its resend interval.
    public let recentlySent: Bool

    public init(resendAfterSeconds: Int?, recentlySent: Bool = false) {
        self.resendAfterSeconds = resendAfterSeconds
        self.recentlySent = recentlySent
    }

    static func capturing(_ send: () async throws -> NativeEmailTokenResponse) async throws -> Self {
        do {
            return try await Self(resendAfterSeconds: send().resendAfterSeconds)
        } catch let error as EmailCodeRecentlySent {
            return Self(resendAfterSeconds: error.retryAfterSeconds, recentlySent: true)
        }
    }
}

/// Resend countdown for the address a code was last sent to. It stores a deadline rather than a
/// tick count, so the remaining time stays right after the app was suspended.
public struct EmailCodeResendState: Equatable, Sendable {
    /// Upper bound that keeps an absurd server value from overflowing date arithmetic.
    private static let maximumSeconds = 86_400

    private var address: String?
    private var seconds = 0
    private var deadline: Date?
    private var recentlySent = false

    public init() {}

    public mutating func record(_ result: EmailCodeSendResult, address: String, now: Date) {
        self.address = Self.normalized(address)
        seconds = min(max(result.resendAfterSeconds ?? 0, 0), Self.maximumSeconds)
        deadline = seconds > 0 ? now.addingTimeInterval(TimeInterval(seconds)) : nil
        recentlySent = result.recentlySent
    }

    /// Whole seconds left for `address`; zero for any other address.
    public func remainingSeconds(for address: String, now: Date) -> Int {
        guard let deadline, self.address == Self.normalized(address) else { return 0 }
        // Capped at the original wait so a clock set backwards cannot lengthen it.
        return min(seconds, max(0, Int(deadline.timeIntervalSince(now).rounded(.up))))
    }

    public func isRecentlySent(to address: String) -> Bool {
        recentlySent && self.address == Self.normalized(address)
    }

    private static func normalized(_ address: String) -> String {
        address.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
    }
}
