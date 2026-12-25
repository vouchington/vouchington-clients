import SwiftUI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

struct NativeReviewExperiencePicker: View {
    @Environment(\.locale)
    private var nativeUiLocale
    let model: ReviewExperiencePickerModel

    var body: some View {
        if model.isAvailable {
            VStack(alignment: .leading, spacing: Spacing.sm) {
                Text(string(.extractedPostsReviewLinkedExperiencesTitle))
                    .font(Typography.headline)
                    .accessibilityAddTraits(.isHeader)
                Text(string(.extractedPostsReviewLinkedExperiencesMatchAnonymity))
                    .font(Typography.subheadline)
                    .foregroundStyle(Colors.secondaryLabel)
                ForEach(model.choices) { experience in
                    choice(experience)
                }
                if model.hasLoaded, !model.hasMore, model.choices.isEmpty {
                    Text(string(.extractedPostsReviewLinkedExperiencesEmpty))
                        .font(Typography.subheadline)
                        .foregroundStyle(Colors.secondaryLabel)
                }
                if model.loadFailed {
                    Text(string(.extractedPostsReviewLinkedExperiencesLoadFailed))
                        .font(Typography.caption)
                        .foregroundStyle(Colors.negativeVote)
                }
                if model.hasMore {
                    loadButton
                }
            }
        }
    }

    private var loadButton: some View {
        HStack(spacing: Spacing.sm) {
            Button(string(
                model.hasLoaded ? .nativeSwiftCommonLoadMore : .extractedPostsReviewLinkedExperiencesChoose
            )) {
                Task { await model.loadMore() }
            }
            .buttonStyle(.bordered)
            .disabled(model.isLoading)
            if model.isLoading {
                ProgressView()
            }
        }
    }

    private func choice(_ experience: ReviewLinkedExperience) -> some View {
        Toggle(isOn: Binding(
            get: { model.isSelected(experience.id) },
            set: { model.setSelected(experience, $0) }
        )) {
            Text(verbatim: UiMessages.string(experience.titleText, locale: nativeUiLocale))
                .authoredContentLanguage(declared: nil, detected: experience.linguaRsDetectedLanguage)
        }
        .disabled(!model.canChange(experience.id))
    }

    private func string(_ key: UiMessageKey) -> String {
        UiMessages.string(key, locale: nativeUiLocale)
    }
}
