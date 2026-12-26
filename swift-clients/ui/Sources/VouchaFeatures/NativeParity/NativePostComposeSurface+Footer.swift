import SwiftUI
import VouchaDesignSystem
import VouchaLocalization

extension NativePostComposeSurface {
    @ViewBuilder
    func drafts(viewModel: NativePostComposeViewModel) -> some View {
        if !viewModel.savedDrafts.isEmpty {
            VStack(alignment: .leading, spacing: Spacing.sm) {
                Text(UiMessages.string(.nativeSwiftPostComposeDrafts, locale: nativeUiLocale))
                    .font(Typography.headline)

                LazyVStack(alignment: .leading, spacing: Spacing.sm) {
                    ForEach(viewModel.savedDrafts) { draft in
                        NativeSurfaceRow(row: draft.row)
                        if !draft.linkedExperiences.isEmpty {
                            Text(UiMessages.string(.extractedPostsReviewLinkedExperiencesTitle, locale: nativeUiLocale))
                                .font(Typography.caption)
                        }
                        ForEach(draft.linkedExperiences) { experience in
                            Text(verbatim: UiMessages.string(experience.titleText, locale: nativeUiLocale))
                                .authoredContentLanguage(declared: nil, detected: experience.linguaRsDetectedLanguage)
                                .font(Typography.subheadline)
                        }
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
