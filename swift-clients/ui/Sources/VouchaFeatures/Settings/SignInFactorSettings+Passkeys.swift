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
        guard addingPasskey, !editing, let createPasskey, !confirmation.isPresented else { return }
        let requested = name.trimmingCharacters(in: .whitespacesAndNewlines)
        guard requested.utf16.count <= 100 else {
            message = .extractedMyPasskeyManagerFailedToAddPasskeyAe611a4c
            return
        }
        await change(failure: .extractedMyPasskeyManagerFailedToAddPasskeyAe611a4c) { token in
            let task = Task { [confirmation, epoch] in
                try await confirmation.registerPasskey(
                    name: requested.isEmpty ? defaultName : requested, expectedSessionEpoch: epoch,
                    create: createPasskey
                )
            }
            registrationTask = task
            defer { if operation == token { registrationTask = nil } }
            let saved: SignInFactor
            do {
                saved = try await withTaskCancellationHandler {
                    try await task.value
                } onCancel: { task.cancel() }
            } catch is CancellationError {
                if current(token) { message = .extractedMyPasskeyManagerPasskeyRegistrationWasCancelled230bcff5 }
                return
            } catch let error as VouchaError where error.apiCode == "PASSKEY_LIMIT_REACHED" {
                if current(token) { message = .settingsPasskeyLimit }
                return
            }
            guard current(token) else { return }
            self[.passkey].invalidateRequestsPreservingPage()
            self[.passkey].replaceItems([saved] + self[.passkey].items.filter { $0.id != saved.id })
            addingPasskey = false
            name = ""
            message = .extractedMyPasskeyManagerPasskeyAddedSuccessfully6cfc7389
            if !self[.passkey].hasLoadedPage { await loadMore(.passkey) }
        }
    }
}
