import Foundation
import Observation
import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

@Observable
@MainActor
final class SignInFactorSettings {
    let client: APIClient
    let confirmation: FreshAccountConfirmationViewModel
    let epoch: UInt64
    private var passkeys = CursorPaginationState<SignInFactor>()
    private var authenticators = CursorPaginationState<SignInFactor>()
    private var active = true
    var operation: UUID?
    var awaitingConfirmation = false
    var createPasskey: PasskeyCreator?
    let recovery: PasskeyRegistrationRecovery
    var needsPasskeyCheck: Bool
    var passkeyNotice: UiMessageKey?
    var registrationTask: Task<SignInFactor, Error>?
    var addingPasskey = false
    var editing = false
    var name = ""
    var code = ""
    var setup: AuthenticatorSetup?
    var verificationProof: String?
    var verificationContext: AccountConfirmationContext?
    var message: UiMessageKey?

    init(
        client: APIClient, confirmation: FreshAccountConfirmationViewModel, accountID: String,
        recoveryDirectory: URL = .applicationSupportDirectory
    ) {
        let recovery = PasskeyRegistrationRecovery(
            origin: client.baseURL, accountID: accountID, directory: recoveryDirectory
        )
        self.recovery = recovery
        needsPasskeyCheck = recovery.needsCheck
        self.client = client
        self.confirmation = confirmation
        epoch = client.sessionEpoch
        createPasskey = Self.platformCreator(baseURL: client.baseURL)
    }

    var isCurrent: Bool {
        active && epoch == client.sessionEpoch
    }

    var busy: Bool {
        operation != nil
    }

    subscript(kind: SignInFactorKind) -> CursorPaginationState<SignInFactor> {
        get { kind == .passkey ? passkeys : authenticators }
        set {
            if kind == .passkey { passkeys = newValue } else { authenticators = newValue }
        }
    }

    func load() async {
        guard isCurrent else { return }
        async let devices: Void = loadMore(.passkey)
        async let apps: Void = loadMore(.authenticator)
        _ = await (devices, apps)
    }

    func loadMore(_ kind: SignInFactorKind) async {
        if kind == .passkey, needsPasskeyCheck || recovery.needsCheck {
            await checkInterruptedPasskey()
            return
        }
        guard isCurrent, let request = self[kind].beginNextPage() else { return }
        do {
            let page: Page<SignInFactor> = try await client.send(
                .signInFactors(kind, after: request.cursor), expectedSessionEpoch: epoch
            )
            guard isCurrent, !Task.isCancelled else {
                self[kind].cancel(request)
                return
            }
            self[kind].complete(
                request,
                items: page.results,
                endCursor: page.pageInfo.endCursor,
                hasNextPage: page.pageInfo.hasNextPage
            )
        } catch is CancellationError {
            self[kind].cancel(request)
        } catch {
            self[kind].fail(request, error: error as? VouchaError ?? .api(statusCode: 0, preconditionCode: nil))
        }
    }

    func invalidate() {
        active = false
        dismiss()
    }

    func dismiss() {
        cancelSetup()
        passkeyNotice = nil
        needsPasskeyCheck = recovery.needsCheck
        passkeys.reset()
        authenticators.reset()
    }

    func cancelSetup() {
        confirmation.unusedRegistration = nil
        registrationTask?.cancel()
        registrationTask = nil
        addingPasskey = false
        if awaitingConfirmation { confirmation.cancel() }
        awaitingConfirmation = false
        operation = nil
        message = nil
        editing = false
        name = ""
        setup = nil
        discardCode()
    }

    func discardCode() {
        verificationProof = nil
        verificationContext = nil
        code = ""
    }

    func current(_ token: UUID) -> Bool {
        guard isCurrent else {
            invalidate()
            return false
        }
        return operation == token && !Task.isCancelled
    }

    func authorize(_ description: UiMessageKey, token: UUID) async throws -> String {
        guard !confirmation.isPresented, current(token) else { throw CancellationError() }
        awaitingConfirmation = true
        defer { if operation == token { awaitingConfirmation = false } }
        let proof = try await confirmation.authorize(description: description)
        guard current(token) else { throw CancellationError() }
        return proof
    }
}
