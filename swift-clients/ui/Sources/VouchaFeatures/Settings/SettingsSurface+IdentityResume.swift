import SwiftUI
import VouchaDesignSystem
import VouchaLocalization

extension SettingsSurface {
    @ViewBuilder
    var identityVerificationAction: some View {
        if viewModel.canShowVerification {
            Button(UiMessages.string(.settingsIdentityVerificationContinue, locale: nativeUiLocale)) {
                guard verificationTask == nil else { return }
                verificationTask = Task {
                    defer { verificationTask = nil }
                    await viewModel.resumeVerification { url in
                        await withCheckedContinuation { continuation in
                            openURL(url) { accepted in continuation.resume(returning: accepted) }
                        }
                    }
                }
            }
            .disabled(viewModel.identityResume.attempt != nil)
            .onDisappear { verificationTask?.cancel() }
            if viewModel.identityResume.failed {
                Text(UiMessages.string(.sharedRequestErrorRetrieveVerification, locale: nativeUiLocale))
                    .foregroundStyle(Colors.secondaryLabel)
            }
        }
    }
}
