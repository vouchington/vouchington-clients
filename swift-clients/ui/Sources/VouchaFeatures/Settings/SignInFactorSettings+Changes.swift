import Foundation
import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

extension SignInFactorSettings {
    var canVerify: Bool {
        !busy && isCurrent && setup != nil && verificationProof != nil && code.utf8.count == 6 &&
            code.utf8.allSatisfy { (48 ... 57).contains($0) }
    }

    func startSetup() async {
        guard editing, setup == nil else { return }
        let requestedName = name.trimmingCharacters(in: .whitespacesAndNewlines)
        guard requestedName.utf16.count <= 100 else {
            message = .extractedMyTotpManagerFailedToStartSetup7f474813
            return
        }
        await change(failure: .extractedMyTotpManagerFailedToStartSetup7f474813) { token in
            let proof = try await authorize(.extractedMyTotpManagerAddAuthenticator5e75b362, token: token)
            let response: AuthenticatorSetup = try await client.send(
                .startAuthenticator(name: requestedName.isEmpty ? nil : requestedName, proof: proof),
                expectedSessionEpoch: epoch
            )
            guard current(token) else { return }
            setup = response
        }
    }

    /// Ask for the second proof before accepting a short-lived code from the new app.
    func confirmSetup() async {
        guard setup != nil, verificationProof == nil else { return }
        await change(failure: .sharedReauthConfirmationExpired) { token in
            let proof = try await authorize(.extractedTotpManagerSetupFlowVerifyAndSave42090fcb, token: token)
            guard current(token), let context = client.accountConfirmationContext() else { return }
            code = ""
            verificationContext = context
            verificationProof = proof
        }
    }

    func verifySetup() async {
        guard isCurrent else {
            invalidate()
            return
        }
        guard canVerify, let id = setup?.authenticator.id, let proof = verificationProof else { return }
        guard let verificationContext, verificationContext == client.accountConfirmationContext() else {
            cancelSetup()
            message = .sharedReauthConfirmationExpired
            return
        }
        let submitted = code
        discardCode()
        await change(failure: .extractedMyTotpManagerFailedToVerifyCodeEff1b93c) { token in
            let response: AuthenticatorVerification = try await client.send(
                .verifyAuthenticator(id: id, code: submitted, proof: proof), expectedSessionEpoch: epoch
            )
            guard current(token) else { return }
            self[.authenticator].invalidateRequestsPreservingPage()
            self[.authenticator].replaceItems([response.authenticator] + self[.authenticator].items)
            cancelSetup()
            message = .extractedMyTotpManagerAuthenticatorAddedSuccessfully960de9d4
            if !self[.authenticator].hasLoadedPage { await loadMore(.authenticator) }
        }
    }

    func remove(_ kind: SignInFactorKind, id: String) async {
        guard kind != .passkey || !needsPasskeyCheck else { return }
        guard !editing, !addingPasskey, self[kind].items.contains(where: { $0.id == id }) else { return }
        let failure: UiMessageKey = kind == .passkey ? .extractedMyPasskeyManagerFailedToRemovePasskey5c94cb38 :
            .extractedMyTotpManagerFailedToRemoveAuthenticator07cfc08f
        await change(failure: failure) { token in
            let proof = try await authorize(FreshAccountConfirmationViewModel.defaultDescriptionKey, token: token)
            let _: EmptyResponse = try await client.send(
                .removeSignInFactor(kind, id: id, proof: proof), expectedSessionEpoch: epoch
            )
            guard current(token) else { return }
            self[kind].invalidateRequestsPreservingPage()
            self[kind].remove { $0.id == id }
            message = kind == .passkey ? .extractedMyPasskeyManagerPasskeyRemoved11097d9d :
                .extractedMyTotpManagerAuthenticatorRemoved151cad93
            if !self[kind].hasLoadedPage { await loadMore(kind) }
        }
    }

    func change(failure: UiMessageKey, operation body: (UUID) async throws -> Void) async {
        guard !busy, isCurrent else { return }
        let token = UUID()
        operation = token
        message = nil
        defer { if operation == token { operation = nil } }
        do {
            try await body(token)
        } catch is CancellationError {
            if !isCurrent { invalidate() }
        } catch {
            guard current(token) else { return }
            if case AccountConfirmationError.contextChanged = error {
                cancelSetup()
                message = .sharedReauthConfirmationExpired
            } else {
                message = AccountChangeFailureMessage.key(for: error, context: .signInMethodRemoval) ?? failure
            }
        }
    }
}
