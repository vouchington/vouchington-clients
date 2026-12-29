import SwiftUI
import VouchaAPI
import VouchaAuth
import VouchaCore
import VouchaDesignSystem
import VouchaLocalization

struct NativeCommentThreadComposerState: Identifiable {
    enum Kind: Hashable {
        case reply(parentId: String)
        case edit(postId: String)
        case report(postId: String)
        case delete(postId: String, expectedRemoved: Bool = false)
    }

    let id = UUID()
    let kind: Kind
    var markdown: String
    var editEpoch: UInt64?
    var reviewExperiences: ReviewExperiencePickerModel?
    var reason: String = "spam"
    var note: String = ""
    var turnstileToken: String?
}

struct NativeCommentThreadComposerSheet: View {
    @Environment(\.locale)
    var nativeUiLocale
    @State
    var composer: NativeCommentThreadComposerState
    @Binding
    var showingTurnstile: Bool
    let viewModel: NativeCommentThreadViewModel?
    let client: APIClient?
    let turnstileSiteKey: String?
    let onSubmit: (NativeCommentThreadComposerState) async -> Void
    let onCancel: () -> Void
    let onCaptureTurnstile: (String) -> Void

    init(
        composer: NativeCommentThreadComposerState,
        showingTurnstile: Binding<Bool>,
        viewModel: NativeCommentThreadViewModel? = nil,
        client: APIClient? = nil,
        turnstileSiteKey: String?,
        onSubmit: @escaping (NativeCommentThreadComposerState) async -> Void,
        onCancel: @escaping () -> Void,
        onCaptureTurnstile: @escaping (String) -> Void
    ) {
        _composer = State(initialValue: composer)
        _showingTurnstile = showingTurnstile
        self.viewModel = viewModel
        self.client = client
        self.turnstileSiteKey = turnstileSiteKey
        self.onSubmit = onSubmit
        self.onCancel = onCancel
        self.onCaptureTurnstile = onCaptureTurnstile
    }

    private func turnstileAction(for kind: NativeCommentThreadComposerState.Kind) -> AppAttestActionTag {
        if case .report = kind { return .reportsCreate }
        return .postsCreate
    }

    func turnstileChallenge(composer: Binding<NativeCommentThreadComposerState>) -> NativeTurnstileChallengeView {
        NativeTurnstileChallengeView(
            siteKey: turnstileSiteKey ?? AppConfig.shared.requiredTurnstileSiteKey,
            action: turnstileAction(for: composer.wrappedValue.kind),
            baseURL: client?.baseURL ?? AppConfig.shared.baseURL
        ) { token in
            composer.wrappedValue.turnstileToken = token
            onCaptureTurnstile(token)
        }
    }

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.md) {
            Text(UiMessages.string(title, locale: nativeUiLocale))
                .font(Typography.headline)

            if case .edit = composer.kind, let viewModel, viewModel.editorRequiresRefresh {
                Text(UiMessages.string(.nativeSwiftModerationReportsReviewQueueUpdateFailed, locale: nativeUiLocale))
                Button(UiMessages.string(.nativeSwiftModerationReportsReviewQueueRefresh, locale: nativeUiLocale)) {
                    Task {
                        if let refreshed = await viewModel.refreshEditor(composer) {
                            composer.editEpoch = refreshed.editEpoch
                            composer.reviewExperiences = refreshed.reviewExperiences
                        }
                    }
                }
            } else if let admissionErrorMessageKey {
                Text(UiMessages.string(admissionErrorMessageKey, locale: nativeUiLocale))
                    .font(Typography.subheadline)
                    .foregroundStyle(Colors.secondaryLabel)
                    .accessibilityAddTraits(.isStaticText)
            }

            if case .report = composer.kind {
                Picker(
                    UiMessages.string(.nativeSwiftCommunitiesReason, locale: nativeUiLocale),
                    selection: $composer.reason
                ) {
                    Text(UiMessages.string(.nativeSwiftCommentThreadSpam, locale: nativeUiLocale)).tag("spam")
                    Text(UiMessages.string(.nativeSwiftCommentThreadMisinformation, locale: nativeUiLocale))
                        .tag("misinformation")
                    Text(UiMessages.string(.nativeSwiftCommentThreadHarassment, locale: nativeUiLocale))
                        .tag("harassment")
                    Text(UiMessages.string(.nativeSwiftCommentThreadVoteManipulation, locale: nativeUiLocale))
                        .tag("vote_manipulation")
                    Text(UiMessages.string(.nativeSwiftCommentThreadIllegalContent, locale: nativeUiLocale))
                        .tag("illegal_content")
                    Text(UiMessages.string(.nativeSwiftCommentThreadOther, locale: nativeUiLocale)).tag("other")
                }
                .pickerStyle(.menu)
                TextField(
                    UiMessages.string(.nativeSwiftCommunitiesNote, locale: nativeUiLocale),
                    text: $composer.note,
                    axis: .vertical
                )
                .textFieldStyle(.roundedBorder)
            } else if !hideStaleDraft {
                NativeMarkdownEditor(client: client, markdown: $composer.markdown)
            }

            if case .edit = composer.kind {
                if !hideStaleDraft, let picker = composer.reviewExperiences {
                    ScrollView {
                        NativeReviewExperiencePicker(model: picker)
                            .disabled(isSaving)
                            .frame(maxWidth: .infinity, alignment: .leading)
                    }
                }
            } else {
                Button(UiMessages.string(
                    composer.turnstileToken == nil
                        ? .nativeSwiftCommonVerify
                        : .nativeSwiftCommonVerified,
                    locale: nativeUiLocale
                )) {
                    showingTurnstile = true
                }
                .buttonStyle(.bordered)
            }

            HStack {
                Button(UiMessages.string(.nativeSwiftCommonCancel, locale: nativeUiLocale), action: onCancel)
                Spacer()
                Button(UiMessages.string(title, locale: nativeUiLocale)) {
                    Swift.Task { await onSubmit(composer) }
                }
                .buttonStyle(.borderedProminent)
                .disabled(submitDisabled)
            }
        }
        .padding(Spacing.md)
        .sheet(isPresented: $showingTurnstile) {
            turnstileChallenge(composer: $composer)
        }
    }
}

private extension NativeCommentThreadComposerSheet {
    var title: UiMessageKey {
        switch composer.kind {
        case .reply: .nativeSwiftCommentThreadActionRowReply
        case .edit: .nativeSwiftCommonSave
        case .report: .nativeSwiftCommentThreadActionRowReport
        case .delete: .nativeSwiftCommonDelete
        }
    }

    var hideStaleDraft: Bool {
        guard case .edit = composer.kind, let viewModel, let epoch = composer.editEpoch else { return false }
        return !viewModel.sessionIsActive || viewModel.client?.sessionEpoch != epoch
    }

    var isSaving: Bool {
        if case .loading = viewModel?.mutationState { return true }
        return false
    }

    var submitDisabled: Bool {
        if isSaving { return true }
        if case .edit = composer.kind, viewModel?.editorRequiresRefresh == true { return true }
        return switch composer.kind {
        case .reply, .edit:
            composer.markdown.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
        case .report:
            composer.reason.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
        case .delete:
            false
        }
    }

    var admissionErrorMessageKey: UiMessageKey? {
        guard case let .error(.api(_, code)) = viewModel?.mutationState else { return nil }
        return NativeContributionAdmissionPresentation.messageKey(code)
    }
}
