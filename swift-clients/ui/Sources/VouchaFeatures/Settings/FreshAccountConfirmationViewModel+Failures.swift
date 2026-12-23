import Foundation
import VouchaCore
import VouchaLocalization
#if canImport(AuthenticationServices)
    import AuthenticationServices
#endif

extension FreshAccountConfirmationViewModel {
    /// A coded confirmation failure names its recovery: confirm again after an expiry, or choose
    /// another method when a 403 says the proof belongs to another session.
    func failureMessage(_ error: Error, emailCode: Bool) -> UiMessage {
        if let key = AccountChangeFailureMessage.key(for: error, context: .providerReAuth) {
            return .init(key)
        }
        if emailCode {
            switch error as? VouchaError {
            case .api(400, _), .api(410, _), .apiMessage(400, _, _), .apiMessage(410, _, _):
                return .init(.extractedMyEmailManagerInvalidOrExpiredVerificationCode9b5b98fe)
            default: break
            }
        }
        return .init(.extractedAuthMfaStepUnableToVerifyPleaseTryAgainB7979b96)
    }

    #if canImport(AuthenticationServices)
        /// Drops the used challenge so the method list offers Apple again.
        func appleAuthorizationFailed(_ error: Error) {
            appleChallenge = nil
            errorMessage = .init((error as? ASAuthorizationError)?.code == .canceled
                ? .sharedReauthConfirmationCanceled
                : .extractedAuthMfaStepUnableToVerifyPleaseTryAgainB7979b96)
        }
    #endif
}
