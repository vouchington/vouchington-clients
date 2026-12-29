import SwiftUI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

struct SignInFactorSection: View {
    @Environment(\.locale)
    private var locale
    @Bindable
    var model: SignInFactorSettings

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.md) {
            if model.isCurrent {
                factorList(.passkey, title: .extractedMyPasskeyManagerPasskeysC87ccdb4)
                if let notice = model.passkeyNotice {
                    Text(text(notice))
                }
                if model.createPasskey != nil || model.needsPasskeyCheck {
                    passkeyEnrollment
                }
                factorList(.authenticator, title: .extractedMyTotpManagerAuthenticatorAppsF06f5e1d)
                if model.editing {
                    enrollment
                } else {
                    Button(text(.extractedMyTotpManagerAddAuthenticator5e75b362)) {
                        model.message = nil
                        model.editing = true
                    }
                    .disabled(model.addingPasskey || model.busy)
                }
                if model.busy { ProgressView() }
                if let message = model.message {
                    Text(text(message))
                        .accessibilityIdentifier("sign-in-factor-message")
                }
            }
        }
        .task(id: ObjectIdentifier(model)) { await model.load() }
        .onDisappear { model.dismiss() }
    }

    private func factorList(_ kind: SignInFactorKind, title: UiMessageKey) -> some View {
        let page = model[kind]
        let action: UiMessageKey = kind == .passkey ? .extractedPasskeyManagerPasskeyListRemoveC3812fc4 :
            .extractedTotpManagerAuthenticatorListRemoveC3812fc4
        return VStack(alignment: .leading, spacing: Spacing.sm) {
            Text(text(title)).font(.headline).accessibilityAddTraits(.isHeader)
            ForEach(page.items) { factor in
                HStack {
                    Text(verbatim: UiMessages.string(.userContent(factor.name), locale: locale))
                    Spacer()
                    Button(text(action), role: .destructive) {
                        Task { await model.remove(kind, id: factor.id) }
                    }
                    .disabled(model.editing || model.addingPasskey || model.busy ||
                        (kind == .passkey && model.needsPasskeyCheck))
                }
                .accessibilityElement(children: .contain)
            }
            if page.isLoading { ProgressView() }
            HybridPaginationControl(
                hasMore: page.hasMore,
                isLoading: page.isLoading,
                hasError: page.lastError != nil,
                isDisabled: model.busy
            ) { await model.loadMore(kind) }
        }
    }

    @ViewBuilder
    private var enrollment: some View {
        Group {
            if let setup = model.setup {
                Text(text(.extractedTotpManagerSetupFlowOrEnterThisCodeManuallyBab8ed0c))
                Text(verbatim: UiMessages.string(.protocolValue(setup.secret), locale: locale))
                    .font(.body.monospaced())
                    .textSelection(.enabled)
                    .privacySensitive()
                if model.verificationProof != nil {
                    SecureField(text(.extractedTotpManagerSetupFlowEnterThe6DigitCodeFrom0fb3dfb0), text: $model.code)
                    Button(text(.extractedTotpManagerSetupFlowVerifyAndSave42090fcb)) {
                        Task { await model.verifySetup() }
                    }
                    .disabled(!model.canVerify)
                } else {
                    Button(text(.extractedTotpManagerAuthenticatorListConfirmEebdd24a)) {
                        Task { await model.confirmSetup() }
                    }
                }
            } else {
                TextField(text(.extractedTotpManagerSetupFlowAuthenticatorNameOptional4c1f1e74), text: $model.name)
                Button(text(.extractedTotpManagerSetupFlowStartSetup76e684d8)) {
                    Task { await model.startSetup() }
                }
            }
        }
        .disabled(model.busy)
        Button(text(.commonCancel), role: .cancel) { model.cancelSetup() }
            .disabled(model.busy)
    }

    @ViewBuilder
    private var passkeyEnrollment: some View {
        if model.needsPasskeyCheck {
            if model.passkeyNotice == .settingsPasskeyRegistrationCheckFailed {
                Button(text(.nativeCommonRetry)) { Task { await model.checkInterruptedPasskey() } }
                    .disabled(model.busy || model[.passkey].isLoading)
            }
        } else if model.addingPasskey {
            TextField(text(.extractedPasskeyManagerAddPasskeyFormPasskeyNameOptional0100d267), text: $model.name)
                .disabled(model.busy)
            Button(text(.extractedPasskeyManagerAddPasskeyFormCreatePasskeyFb92febd)) {
                let fallback = text(.extractedMyPasskeyManagerMyPasskeyE8f5c02d)
                Task { await model.addPasskey(defaultName: fallback) }
            }
            .disabled(model.busy)
            Button(text(.commonCancel), role: .cancel) { model.cancelSetup() }
                .disabled(model.busy)
        } else {
            Button(text(.extractedMyPasskeyManagerAddPasskeyFfc92f64)) {
                model.message = nil
                model.addingPasskey = true
            }
            .disabled(model.editing || model.busy)
        }
    }

    private func text(_ key: UiMessageKey) -> String {
        UiMessages.string(key, locale: locale)
    }
}
