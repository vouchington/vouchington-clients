import SwiftUI
import VouchaDesignSystem
import VouchaLocalization

struct EmailOTPCodeStep: View {
    @Environment(\.locale)
    private var locale
    @Bindable
    var viewModel: EmailOTPViewModel
    @Binding
    var showingTurnstile: Bool

    var body: some View {
        VStack(spacing: Spacing.lg) {
            Spacer()
            header
            form
            Spacer()
        }
        .padding(Spacing.lg)
        #if os(iOS)
            .toolbar {
                ToolbarItemGroup(placement: .keyboard) {
                    // Keep verification accessible while the keyboard is visible.
                    Button {
                        Task { await viewModel.verifyCode() }
                    } label: {
                        Text(UiMessages.string(.nativeAuthVerifyCode, locale: locale))
                    }
                    .disabled(!viewModel.canVerifyCode)
                }
            }
        #endif
    }

    private var header: some View {
        VStack(spacing: Spacing.sm) {
            Image(systemName: "number.circle.fill")
                .font(.system(size: 56))
                .foregroundStyle(Colors.primary)

            Text(UiMessages.string(.nativeAuthCheckEmail, locale: locale))
                .font(Typography.headline)

            Text(
                UiMessages.string(
                    .nativeAuthCodeSent,
                    parameters: ["email": viewModel.email],
                    locale: locale
                )
            )
            .font(Typography.subheadline)
            .foregroundStyle(Colors.secondaryLabel)
            .multilineTextAlignment(.center)

            if viewModel.codeWasRecentlySent {
                Text(UiMessages.string(.extractedEmailCodeResendRecentlySent, locale: locale))
                    .font(Typography.subheadline)
                    .multilineTextAlignment(.center)
            }
        }
    }

    private var form: some View {
        VStack(spacing: Spacing.md) {
            TextField(UiMessages.string(.nativeAuthVerifyCode, locale: locale), text: $viewModel.code)
                .textFieldStyle(.roundedBorder)
            #if os(iOS)
                .keyboardType(.asciiCapable)
                .textInputAutocapitalization(.characters)
                .autocorrectionDisabled()
                .textContentType(.oneTimeCode)
            #endif
                .submitLabel(.go)
                .onSubmit { Task { await viewModel.verifyCode() } }

            if let error = viewModel.errorMessage {
                Text(verbatim: UiMessages.string(error, locale: locale))
                    .font(Typography.caption)
                    .foregroundStyle(Colors.negativeVote)
            }

            Button {
                Task { await viewModel.verifyCode() }
            } label: {
                if viewModel.isLoading {
                    ProgressView()
                } else {
                    Text(UiMessages.string(.nativeAuthVerifyCode, locale: locale))
                }
            }
            .frame(maxWidth: .infinity)
            .buttonStyle(.borderedProminent)
            .controlSize(.large)
            .disabled(!viewModel.canVerifyCode)

            resendControls

            Button(UiMessages.string(.nativeAuthDifferentEmail, locale: locale)) {
                viewModel.step = .enterEmail
                viewModel.code = ""
                viewModel.errorMessage = nil
            }
            .buttonStyle(.plain)
            .foregroundStyle(Colors.secondaryLabel)
            .font(Typography.subheadline)
        }
        .padding(.horizontal, Spacing.xl)
    }

    @ViewBuilder
    private var resendControls: some View {
        // A resend is a new send, so it needs its own bot check.
        if viewModel.resendSecondsRemaining == 0 {
            Button(UiMessages.string(
                viewModel.turnstileToken == nil ? .nativeAuthVerify : .nativeAuthVerified,
                locale: locale
            )) { showingTurnstile = true }
                .buttonStyle(.bordered)
        }
        Button(UiMessages.string(
            emailCodeSendMessage(
                secondsRemaining: viewModel.resendSecondsRemaining,
                idle: .extractedMfaReauthDialogVerificationPanesResend1f948437
            ),
            locale: locale
        )) { Task { await viewModel.requestCode() } }
            .disabled(!viewModel.canRequestCode)
    }
}
