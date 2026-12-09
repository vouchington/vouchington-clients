import Foundation
import Observation
import VouchaAPI
import VouchaAuth
import VouchaCore
import VouchaLocalization
import VouchaModels

/// The step within the email OTP sign-in flow.
public enum OTPStep: Equatable {
    case enterEmail
    case enterCode
    case mfaChallenge(loginAttemptId: String)
}

@Observable
@MainActor
public final class EmailOTPViewModel {
    public var step: OTPStep = .enterEmail
    public var email: String = ""
    public var code: String = ""
    public var turnstileToken: String?
    public var uiLocale: String?
    public var isLoading: Bool = false
    public var errorMessage: UiVerbatimText?

    public private(set) var didSucceed: Bool = false
    /// Stable VM for the MFA challenge step; set once when verifyCode succeeds with MFA required.
    public private(set) var mfaChallengeVM: MFAChallengeViewModel?
    private let signInService: SignInService
    private let now: () -> Date
    public private(set) var resendDeadline: Date?
    public private(set) var recentlySent = false

    /// Creates a view model backed by the given sign-in service.
    public init(
        signInService: SignInService,
        uiLocale: UiLocale = UiLocaleResolver.resolve(savedUiLocale: nil),
        initialEmail: String? = nil,
        initialCode: String? = nil,
        initialTurnstileToken: String? = nil,
        now: @escaping () -> Date = { Date() }
    ) {
        self.signInService = signInService
        self.now = now
        self.uiLocale = uiLocale.rawValue
        email = initialEmail ?? ""
        code = initialCode ?? ""
        turnstileToken = initialTurnstileToken
        if !email.isEmpty, !code.isEmpty {
            step = .enterCode
        }
    }

    var turnstileBaseURL: URL {
        signInService.baseURL
    }

    /// Whether `requestCode()` can proceed: either a Turnstile token is present, or App Attest
    /// can stand in for it. UI layers use this to enable the Send Code button.
    public var canRequestCode: Bool {
        !email
            .isEmpty && !isLoading && remainingSeconds == 0 &&
            (turnstileToken != nil || signInService.canBypassTurnstileWithAppAttest)
    }

    public var remainingSeconds: Int {
        max(0, Int(ceil(resendDeadline?.timeIntervalSince(now()) ?? 0)))
    }

    private func startCooldown(_ seconds: Int?) {
        resendDeadline = seconds.flatMap { $0 > 0 ? now().addingTimeInterval(TimeInterval($0)) : nil }
    }

    public var canVerifyCode: Bool {
        EmailVerificationCode.normalized(code) != nil && !isLoading
    }

    /// Requests an OTP code for the entered email address.
    public func requestCode() async {
        guard !email.isEmpty, !isLoading, remainingSeconds == 0 else { return }
        guard turnstileToken != nil || signInService.canBypassTurnstileWithAppAttest else {
            errorMessage = localizedVerificationRequired
            return
        }
        isLoading = true
        errorMessage = nil
        do {
            let seconds = try await signInService.requestEmailOTP(
                email: email,
                turnstileToken: turnstileToken,
                uiLocale: uiLocale
            )
            startCooldown(seconds)
            recentlySent = false
            step = .enterCode
        } catch let error as EmailCodeRecentlySent {
            startCooldown(error.retryAfter)
            recentlySent = true
            step = .enterCode
        } catch let error as VouchaError where error.isTurnstileTokenRequired {
            // The App Attest bypass looked available (`canBypassTurnstileWithAppAttest`) but
            // failed or was rejected server-side. Show the same prompt as the pre-flight gate
            // above, matching how the post-compose/topic-recommendation flows move into a
            // "verification required" state rather than surfacing the raw precondition code.
            errorMessage = localizedVerificationRequired
        } catch {
            errorMessage = .verbatim(error.localizedDescription)
        }
        turnstileToken = nil
        isLoading = false
    }

    /// Verifies the entered OTP code and advances to MFA if required.
    public func verifyCode() async {
        guard !isLoading, let normalized = EmailVerificationCode.normalized(code) else { return }
        code = normalized
        isLoading = true
        errorMessage = nil
        do {
            if let challenge = try await signInService.verifyEmailOTP(email: email, code: code) {
                mfaChallengeVM = MFAChallengeViewModel(
                    loginAttemptId: challenge.loginAttemptId,
                    signInService: signInService
                )
                step = .mfaChallenge(loginAttemptId: challenge.loginAttemptId)
            } else {
                didSucceed = true
            }
        } catch {
            errorMessage = .verbatim(error.localizedDescription)
        }
        isLoading = false
    }

    /// Called when MFA TOTP verification completes successfully.
    public func didCompleteMFA() {
        didSucceed = true
    }

    static func defaultUiLocale(preferredLanguages: [String] = Locale.preferredLanguages) -> String? {
        UiLocaleResolver.resolve(savedUiLocale: nil, preferredLanguages: preferredLanguages).rawValue
    }

    private var localizedVerificationRequired: UiVerbatimText {
        .message(.nativeAuthVerificationTokenRequired)
    }

    static func normalizeUiLocale(_ tag: String) -> String? {
        UiLocale.normalized(tag)?.rawValue
    }

    static func normalizeUiLocale(_ tag: String, supportedUiLocales: Set<String>) -> String? {
        let normalized = tag.trimmingCharacters(in: .whitespacesAndNewlines)
            .replacingOccurrences(of: "_", with: "-")
            .lowercased()
        guard !normalized.isEmpty else { return nil }
        if supportedUiLocales.contains(normalized) {
            return normalized
        }
        guard let base = normalized.split(separator: "-").first.map(String.init), !base.isEmpty else {
            return nil
        }
        return supportedUiLocales.contains(base) ? base : nil
    }
}
