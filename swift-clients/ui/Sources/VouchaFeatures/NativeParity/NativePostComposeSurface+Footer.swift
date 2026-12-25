import SwiftUI
import VouchaDesignSystem
import VouchaLocalization

extension NativePostComposeSurface {
    @ViewBuilder
    func drafts(viewModel: NativePostComposeViewModel) -> some View {
        if !viewModel.drafts.isEmpty {
            VStack(alignment: .leading, spacing: Spacing.sm) {
                Text(UiMessages.string(.nativeSwiftPostComposeDrafts, locale: nativeUiLocale))
                    .font(Typography.headline)

                LazyVStack(alignment: .leading, spacing: Spacing.sm) {
                    ForEach(viewModel.drafts) { row in
                        NativeSurfaceRow(row: row)
                    }
                }
            }
        }
    }

    func composeActions(viewModel: NativePostComposeViewModel) -> some View {
        HStack(spacing: Spacing.sm) {
            Button(UiMessages.string(.nativeSwiftPostComposeSaveDraft, locale: nativeUiLocale)) {
                viewModel.saveDraft()
            }
            .buttonStyle(.bordered)
            .disabled(!viewModel.canSaveDraft)

            Button(UiMessages.string(.nativeSwiftPostComposePublish, locale: nativeUiLocale)) {
                Task { await viewModel.publish() }
            }
            .buttonStyle(.borderedProminent)
            .disabled(!viewModel.canPublish)
        }
    }
}
