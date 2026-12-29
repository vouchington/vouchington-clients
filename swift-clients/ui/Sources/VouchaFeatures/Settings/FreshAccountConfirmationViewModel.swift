import Foundation
import Observation
import VouchaAPI
import VouchaAuth
import VouchaCore
import VouchaLocalization
import VouchaModels

@Observable
@MainActor
public final class FreshAccountConfirmationViewModel {
    public internal(set) var isPresented = false
    public internal(set) var isWorking = false
    public internal(set) var methods: ReAuthMethodsResponse?
    public internal(set) var errorMessage: UiMessage?
    /// Names the change being confirmed.
    public internal(set) var descriptionKey = FreshAccountConfirmationViewModel.defaultDescriptionKey
    public internal(set) var emailSent = false
    var appleChallenge: ReAuthProviderChallengeResponse?
    var brokerFlowID: String?
    var passkeyPagination = CursorPaginationState<AccountConfirmationPasskey>()
    var passkeys: [AccountConfirmationPasskey] {
        passkeyPagination.items
    }

    let googleAssertion: (any FreshProviderAssertion)?
    public var code = ""
    public var usingEmail = true
    let service: FreshAccountConfirmationService
    let broker: NativeOAuthAuthorizationCoordinator?
    var context: AccountConfirmationContext?
    var continuation: CheckedContinuation<String, Error>?
    var generation = UUID()
    let now: () -> Date
    @ObservationIgnored var verificationStarted: ContinuousClock.Instant?
    let proofNow: () -> ContinuousClock.Instant
    @ObservationIgnored var unusedRegistration: RegistrationConfirmation?
    private var resend = EmailCodeResendState()
    private var countdownTick = 0

    public init(
        client: APIClient,
        broker: NativeOAuthAuthorizationCoordinator? = nil,
        googleAssertion: (any FreshProviderAssertion)? = nil,
        proofNow: @escaping () -> ContinuousClock.Instant = { .now },
        now: @escaping () -> Date = { Date() }
    ) {
        self.now = now
        self.proofNow = proofNow
        self.googleAssertion = googleAssertion
        self.broker = broker
        service = FreshAccountConfirmationService(client: client)
    }

    public nonisolated static let defaultDescriptionKey: UiMessageKey =
        .extractedMyMfaReauthDialogVerifyYourIdentityToRemoveYourE7d1fbdb

    public func authorize(
        description: UiMessageKey = FreshAccountConfirmationViewModel.defaultDescriptionKey
    ) async throws -> String {
        guard continuation == nil, !isPresented else { throw AccountConfirmationError.invalidProof }
        // Captured before anything suspends, so the proof belongs to the account that asked.
        guard let context = service.client.accountConfirmationContext() else {
            throw AccountConfirmationError.contextChanged
        }
        verificationStarted = nil
        unusedRegistration = nil
        if case .confirmationReady = broker?.result { broker?.acknowledgeResult() }
        broker?.cancelFreshAccountConfirmation()
        broker?.hasFreshConfirmationOwner = true
        self.context = context
        generation = UUID()
        let request = generation
        methods = nil
        errorMessage = nil
        descriptionKey = description
        emailSent = false
        resend = EmailCodeResendState()
        appleChallenge = nil
        brokerFlowID = nil
        passkeyPagination.reset(items: [])
        code = ""
        isPresented = true
        do {
            let proof = try await withTaskCancellationHandler {
                try await withCheckedThrowingContinuation { continuation in
                    self.continuation = continuation
                    Task { await self.loadMethods(request: request) }
                }
            } onCancel: {
                Task { @MainActor in self.cancel(request: request) }
            }
            try Task.checkCancellation()
            guard generation == request, service.client.accountConfirmationContext() == context else {
                throw AccountConfirmationError.contextChanged
            }
            return proof
        } catch {
            cancel(request: request)
            throw error
        }
    }

    public func cancel() {
        cancel(request: generation)
    }

    func cancel(request: UUID) {
        guard generation == request, isPresented else { return }
        generation = UUID()
        broker?.cancelFreshAccountConfirmation()
        broker?.hasFreshConfirmationOwner = false
        isPresented = false
        isWorking = false
        code = ""
        resend = EmailCodeResendState()
        context = nil
        methods = nil
        appleChallenge = nil
        brokerFlowID = nil
        passkeyPagination.reset(items: [])
        let waiting = continuation
        continuation = nil
        waiting?.resume(throwing: CancellationError())
    }

    func hasCurrentContext(_ request: UUID) async -> Bool {
        guard generation == request, isPresented, let context else { return false }
        let current = service.client.accountConfirmationContext()
        guard generation == request, isPresented else { return false }
        guard current == context else {
            cancel(request: request)
            return false
        }
        return true
    }

    public func sendEmail() async {
        guard methods?.hasEmail == true, resendSecondsRemaining == 0 else { return }
        let owner = generation
        await verifyOperation {
            let result = try await self.service.sendEmail()
            guard await self.hasCurrentContext(owner) else { throw CancellationError() }
            // Re-authentication has one code per session, not per address.
            self.resend.record(result, address: "", now: self.now())
            self.emailSent = true
            if !result.recentlySent {
                self.code = ""
            }
            return nil
        }
    }

    public func verifyCode() async {
        guard canVerifyCode else {
            errorMessage = UiMessage(.extractedAuthMfaStepInvalidVerificationCode4ed23ad3)
            return
        }
        let entered = code
        let email = usingEmail
        await verifyOperation(emailCode: email) {
            if email {
                return try await self.service.verifyEmail(entered)
            }
            return try await self.service.verifyTOTP(entered)
        }
    }
}

public extension FreshAccountConfirmationViewModel {
    /// Seconds until another re-authentication code may be requested.
    var resendSecondsRemaining: Int {
        _ = countdownTick
        return resend.remainingSeconds(for: "", now: now())
    }

    var codeWasRecentlySent: Bool {
        resend.isRecentlySent(to: "")
    }

    var canSendEmail: Bool {
        !isWorking && resendSecondsRemaining == 0
    }

    /// Re-reads the clock so views showing the countdown redraw.
    func refreshResendCountdown() {
        countdownTick &+= 1
    }

    var canVerifyCode: Bool {
        guard !isWorking else { return false }
        if usingEmail {
            return methods?.hasEmail == true && emailSent && EmailVerificationCode.normalized(code) != nil
        }
        return methods?.hasTotp == true && code.utf8.count == 6 && code.utf8.allSatisfy { (48 ... 57).contains($0) }
    }
}
