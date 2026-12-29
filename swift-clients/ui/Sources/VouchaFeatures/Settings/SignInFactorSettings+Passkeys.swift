import Foundation
import VouchaAPI
import VouchaAuth
import VouchaCore
import VouchaLocalization
import VouchaModels

extension SignInFactorSettings {
    typealias PasskeyCreator = @MainActor (PasskeyRegistrationOptions) async throws -> DecodedJSONObject

    /// The release build may opt in only after webcredentials association is verified (#87).
    static func platformCreator(
        baseURL: URL,
        enabled: Bool = Bundle.main.object(forInfoDictionaryKey: "VouchaPasskeyRegistrationEnabled") as? Bool == true
    ) -> PasskeyCreator? {
        guard enabled, baseURL.absoluteString == AppConfig.defaultAPIBaseURL,
              #available(iOS 17.4, *) else { return nil }
        return { options in
            guard let anchor = SignInView.currentPresentationAnchor() else {
                throw AccountConfirmationError.unavailableMethod
            }
            return try await PlatformPasskeyRegistration(anchor: anchor).create(options)
        }
    }

    func addPasskey(defaultName: String) async {
        guard isCurrent, !busy, addingPasskey, !editing, let createPasskey,
              !confirmation.isPresented else { return }
        guard !needsPasskeyCheck, !recovery.needsCheck else {
            await checkInterruptedPasskey()
            return
        }
        let requested = name.trimmingCharacters(in: .whitespacesAndNewlines)
        guard requested.utf16.count <= 100 else {
            message = .extractedMyPasskeyManagerFailedToAddPasskeyAe611a4c
            return
        }
        await change(failure: .extractedMyPasskeyManagerFailedToAddPasskeyAe611a4c) { token in
            let id = UUID()
            let task = beginRegistration(
                id: id, name: requested.isEmpty ? defaultName : requested, createPasskey: createPasskey
            )
            registrationTask = task
            defer { if operation == token { registrationTask = nil } }
            let saved: SignInFactor
            do {
                saved = try await withTaskCancellationHandler {
                    try await task.value
                } onCancel: { task.cancel() }
            } catch {
                try await registrationFailed(error, token: token)
                return
            }
            guard current(token) else { return }
            try recovery.clear(id)
            passkeyNotice = nil
            self[.passkey].invalidateRequestsPreservingPage()
            self[.passkey].replaceItems([saved] + self[.passkey].items.filter { $0.id != saved.id })
            addingPasskey = false
            name = ""
            message = .extractedMyPasskeyManagerPasskeyAddedSuccessfully6cfc7389
            if !self[.passkey].hasLoadedPage { await loadMore(.passkey) }
        }
    }

    private func beginRegistration(
        id: UUID, name: String, createPasskey: @escaping PasskeyCreator
    ) -> Task<SignInFactor, Error> {
        Task { [confirmation, epoch, recovery] in
            do {
                let saved = try await confirmation.registerPasskey(
                    name: name, expectedSessionEpoch: epoch
                ) { options in
                    try await recovery.create(id: id) { try await createPasskey(options) }
                }
                guard !saved.id.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else {
                    throw AccountConfirmationError.unavailableMethod
                }
                recovery.finish(id, error: nil)
                return saved
            } catch {
                recovery.finish(id, error: error)
                throw error
            }
        }
    }

    private func registrationFailed(_ error: Error, token: UUID) async throws {
        guard current(token) else { return }
        let limited = (error as? VouchaError)?.apiCode == "PASSKEY_LIMIT_REACHED"
        if recovery.needsCheck {
            addingPasskey = false
            name = ""
            await checkInterruptedPasskey()
            if limited, current(token) { message = .settingsPasskeyLimit }
        } else if limited {
            message = .settingsPasskeyLimit
        } else if error is CancellationError {
            message = .extractedMyPasskeyManagerPasskeyRegistrationWasCancelled230bcff5
        } else {
            throw error
        }
    }
}
