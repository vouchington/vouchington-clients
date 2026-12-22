import SwiftUI
import VouchaAuth
import VouchaLocalization

extension AndroidSignInView {
    @ViewBuilder
    var turnstileControls: some View {
        if account.config.turnstileSiteKey.isEmpty {
            Text(UiMessages.string(.nativeAuthVerificationTokenRequired, locale: locale))
                .foregroundStyle(.red)
        } else {
            AndroidTurnstileChallenge(
                siteKey: account.config.turnstileSiteKey,
                actionTag: AppAttestActionTag.authEmailAddressTokens.rawValue,
                baseURL: account.config.baseURL
            ) { [challengeID = account.turnstileChallengeID] token in
                account.turnstileTokenDidChange(token, challengeID: challengeID, locale: locale)
            }
            .id(account.turnstileChallengeID)
            .frame(minHeight: 72)
        }
        if account.turnstileToken == nil, account.authError != nil {
            Button(UiMessages.string(.nativeCommonRetry, locale: locale)) {
                account.retryTurnstileChallenge()
            }.disabled(account.isAuthenticating)
        }
    }

    /// Skip bridges non-private signatures, so this takes a plain title rather than a message key.
    func sendButton(idle: String) -> some View {
        let remaining: Int = account.resendSecondsRemaining
        let title: String = remaining > 0 ? countdownTitle(seconds: remaining) : idle
        return Button(title) {
            Task { await account.requestOTP(locale: locale) }
        }.disabled(
            account.isAuthenticating || account.email.isEmpty || account.turnstileToken == nil || remaining > 0
        )
    }

    private func countdownTitle(seconds: Int) -> String {
        let message = UiMessage(
            UiMessageKey.extractedEmailCodeResendResendIn,
            numberParameters: ["seconds": Double(seconds)]
        )
        return UiMessages.string(message, locale: locale)
    }
}
