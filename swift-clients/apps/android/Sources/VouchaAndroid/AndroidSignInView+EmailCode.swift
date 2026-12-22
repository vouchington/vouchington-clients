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

    func sendButton(idle: UiMessageKey) -> some View {
        let remaining = account.resendSecondsRemaining
        let message = remaining > 0
            ? UiMessage(.extractedEmailCodeResendResendIn, numberParameters: ["seconds": Double(remaining)])
            : UiMessage(idle)
        return Button(UiMessages.string(message, locale: locale)) {
            Task { await account.requestOTP(locale: locale) }
        }.disabled(
            account.isAuthenticating || account.email.isEmpty || account.turnstileToken == nil || remaining > 0
        )
    }
}
