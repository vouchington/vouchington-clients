import Foundation
import VouchaCore
import VouchaLocalization

extension AndroidAccount {
    var resendSecondsRemaining: Int {
        _ = countdownTick
        return resend.remainingSeconds(for: email, now: now())
    }

    var codeWasRecentlySent: Bool {
        resend.isRecentlySent(to: email)
    }

    func requestOTP(locale: Locale = .current) async {
        guard !isAuthenticating, turnstileToken != nil, resendSecondsRemaining == 0 else { return }
        isAuthenticating = true
        authError = nil
        defer { isAuthenticating = false }
        do {
            let token = turnstileToken
            defer {
                turnstileToken = nil
                turnstileChallengeID = UUID()
            }
            let address = email
            let result = try await signIn.requestEmailOTP(
                email: address,
                turnstileToken: token,
                uiLocale: UiLocaleResolver.resolve(savedUiLocale: locale.identifier, preferredLanguages: []).rawValue
            )
            try await cookieStorage.flushCheckedPersistence()
            resend.record(result, address: address, now: now())
            otpRequested = true
        } catch {
            turnstileToken = nil
            authError = .verbatim(error.localizedDescription)
        }
    }

    func turnstileTokenDidChange(_ token: String?, challengeID: UUID? = nil, locale _: Locale = .current) {
        guard !isAuthenticating, challengeID == nil || challengeID == turnstileChallengeID else { return }
        turnstileToken = token
        authError = token == nil ? .message(.nativeAuthVerificationTokenRequired) : nil
    }

    func retryTurnstileChallenge() {
        guard !isAuthenticating else { return }
        turnstileToken = nil
        turnstileChallengeID = UUID()
        authError = nil
    }

    func verifyOTP() async {
        guard !isAuthenticating, let normalized = EmailVerificationCode.normalized(otp) else { return }
        otp = normalized
        isAuthenticating = true
        authError = nil
        defer { isAuthenticating = false }
        do {
            let challenge = try await signIn.verifyEmailOTP(email: email, code: otp)
            if let challenge {
                try await cookieStorage.flushCheckedPersistence()
                loginAttemptID = challenge.loginAttemptId
            }
        } catch {
            handleVerificationFailure(error)
        }
    }

    func verifyMFA() async {
        guard let loginAttemptID, !isAuthenticating else { return }
        isAuthenticating = true
        authError = nil
        defer { isAuthenticating = false }
        do {
            try await signIn.verifyMFATOTP(loginAttemptId: loginAttemptID, code: totp)
            self.loginAttemptID = nil
        } catch {
            handleVerificationFailure(error, isMFA: true)
        }
    }

    private func handleVerificationFailure(_ error: Error, isMFA: Bool = false) {
        guard let refreshError = session.lastRefreshErrorMessage else {
            guard isMFA else {
                authError = .verbatim(error.localizedDescription)
                return
            }
            switch (error as? VouchaError)?.apiCode {
            case "MFA_CODE_INVALID":
                authError = .message(.extractedAuthMfaStepInvalidVerificationCode4ed23ad3)
            case "LOGIN_ATTEMPT_EXPIRED":
                authError = .message(.sharedLoginAttemptExpired)
            default:
                authError = .message(.extractedAuthMfaStepUnableToVerifyPleaseTryAgainB7979b96)
            }
            return
        }
        otpRequested = false
        isRestoring = true
        sessionRestoreError = .verbatim(refreshError)
        authError = nil
        loginAttemptID = nil
        otp = ""
        totp = ""
    }

    @discardableResult
    func restartSignIn() -> Bool {
        guard !isAuthenticating else { return false }
        loginAttemptID = nil
        otpRequested = false
        otp = ""
        totp = ""
        turnstileToken = nil
        turnstileChallengeID = UUID()
        authError = nil
        return true
    }
}
