import SwiftUI
import VouchaLocalization
import VouchaModels

public struct ProfileShareAudience: Sendable, Equatable {
    let userId: String
    let audience: UserPrivacyAudience

    public init?(userId: String?, audience: UserPrivacyAudience?) {
        guard let userId, !userId.isEmpty, let audience else { return nil }
        self.userId = userId
        self.audience = audience
    }
}

public extension EnvironmentValues {
    @Entry
    var profileShareAudience: ProfileShareAudience?
}

struct ProfileShareDisclosure: View {
    @Environment(\.locale)
    private var locale
    let profile: ProfileShareAudience
    var body: some View {
        let answer = UiMessages.string(profile.audience.titleKey, locale: locale)
        Text(UiMessages.string(.sharedProfileAudience, parameters: ["audience": answer], locale: locale))
    }
}

struct DistributionNoteField: View {
    @Environment(\.locale)
    private var locale
    @Bindable
    var viewModel: FollowerDistributionViewModel

    var body: some View {
        if let limit = viewModel.noteLimit, limit > 0 {
            TextField(
                UiMessages.string(.nativeSwiftCommunitiesNote, locale: locale),
                text: $viewModel.note,
                axis: .vertical
            )
            .disabled(viewModel.isSharing || viewModel.isSending)
            Text(UiMessages.string(
                .nativeSwiftModerationReportsCharacterLimit,
                parameters: ["count": String(viewModel.trimmedNote?.unicodeScalars.count ?? 0), "limit": String(limit)],
                locale: locale
            ))
            .foregroundStyle(viewModel.noteFits ? Color.secondary : Color.red)
        } else if viewModel.limitLoadFailed {
            Button(UiMessages.string(.nativeCommonRetry, locale: locale)) {
                Task { await viewModel.loadRecipientLimit() }
            }
        }
    }
}

struct ShareNoteSheet: View {
    @Environment(\.locale)
    private var locale
    @Environment(\.dismiss)
    private var dismiss
    @Bindable
    var viewModel: FollowerDistributionViewModel
    let profile: ProfileShareAudience

    var body: some View {
        NavigationStack {
            Form {
                ProfileShareDisclosure(profile: profile)
                DistributionNoteField(viewModel: viewModel)
                if viewModel.error != nil {
                    Text(UiMessages.string(.nativeSwiftFollowerDistributionUnableToShare, locale: locale))
                }
            }
            .navigationTitle(UiMessages.string(.sharedShareWithNote, locale: locale))
            .task { await viewModel.loadRecipientLimit() }
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button(UiMessages.string(.commonCancel, locale: locale)) { dismiss() }
                        .disabled(viewModel.isSharing)
                }
                ToolbarItem(placement: .confirmationAction) {
                    Button(UiMessages.string(.nativeSwiftFollowerDistributionShareWithFollowers, locale: locale)) {
                        Task {
                            if await viewModel.share(withNote: true) { dismiss() }
                        }
                    }
                    .disabled(viewModel.trimmedNote == nil || !viewModel.noteFits || viewModel.isSharing)
                }
            }
        }
        .interactiveDismissDisabled(viewModel.isSharing)
    }
}
