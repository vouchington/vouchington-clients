import AuthenticationServices
import Foundation
import Observation
import VouchaAPI
import VouchaAuth
import VouchaCore
import VouchaLocalization

@Observable
@MainActor
public final class MFAChallengeViewModel {
    enum Origin {
        case brokerOAuth
        case other
    }

    public var code: String = ""
    public var isLoading: Bool = false
    public var errorMessage: UiVerbatimText?
    public private(set) var didSucceed: Bool = false

    private let loginAttemptId: String
    let origin: Origin
    private let signInService: SignInService

    /// Creates a view model for the given MFA login attempt.
    public init(loginAttemptId: String, signInService: SignInService) {
        self.loginAttemptId = loginAttemptId
        self.signInService = signInService
        origin = .other
    }

    init(loginAttemptId: String, signInService: SignInService, origin: Origin) {
        self.loginAttemptId = loginAttemptId
        self.signInService = signInService
        self.origin = origin
    }

    var passkeyProvider: @MainActor () -> (any FreshPasskeyAssertion)? = {
        SignInView.currentPresentationAnchor().map { PlatformFreshPasskeyAssertion(anchor: $0) }
    }

    private(set) var passkeyTask: Task<Void, Never>?

    func startPasskey() {
        guard !isLoading, !didSucceed else { return }
        guard let provider = passkeyProvider() else {
            errorMessage = .message(.nativeSwiftAuthPasskeyWindowUnavailable)
            return
        }
        isLoading = true
        errorMessage = nil
        passkeyTask = Task {
            defer {
                isLoading = false
                passkeyTask = nil
            }
            do {
                try await signInService.verifyMFAPasskey(loginAttemptId: loginAttemptId, provider: provider)
                didSucceed = true
            } catch is CancellationError {
                return
            } catch let error as ASAuthorizationError where error.code == .canceled {
                errorMessage = .message(.nativeSwiftAuthPasskeyCancelled)
            } catch {
                errorMessage = recovery(for: error, authenticator: false)
            }
        }
    }

    private func recovery(for error: Error, authenticator: Bool) -> UiVerbatimText {
        if let limit = error as? MFAChallengeRateLimit {
            return .joined([
                .message(.sharedRateLimitRetryLater),
                .message(.nativeSwiftRouteSurfaceDateValue, dateParameters: [
                    "date": .init(limit.retryAt, dateStyle: .numeric, timeStyle: .standard)
                ])
            ], separator: " ")
        }
        let failure = error as? VouchaError
        if error is URLError || failure?.apiStatusCode == 408 {
            return .message(.extractedAuthLoginFormUnableToConnectPleaseTryAgainA2f03233)
        }
        if case .network = failure {
            return .message(.extractedAuthLoginFormUnableToConnectPleaseTryAgainA2f03233)
        }
        switch failure?.apiStatusCode ?? 0 {
        case 429: return .message(.sharedRateLimitRetryLater)
        case 500 ... 599: return .message(.extractedCommunitiesPersonalEvalsUnavailable)
        default: break
        }
        switch failure?.apiCode {
        case "MFA_CODE_INVALID" where authenticator:
            return .message(.extractedAuthMfaStepInvalidVerificationCode4ed23ad3)
        case "LOGIN_ATTEMPT_EXPIRED": return .message(.sharedLoginAttemptExpired)
        default: return .message(.extractedAuthMfaStepUnableToVerifyPleaseTryAgainB7979b96)
        }
    }

    /// Submits the TOTP code for the current login attempt.
    public func submitCode() async {
        guard !code.isEmpty, !isLoading, !didSucceed else { return }
        isLoading = true
        errorMessage = nil
        do {
            try await signInService.verifyMFATOTP(loginAttemptId: loginAttemptId, code: code)
            didSucceed = true
        } catch {
            errorMessage = recovery(for: error, authenticator: true)
        }
        isLoading = false
    }
}
