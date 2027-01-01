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
    @Entry
    var retainedAccountEpoch: UInt64?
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
            .disabled(viewModel.isSharing || viewModel.isSending || viewModel.checkingAudience)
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
    @Environment(\.scenePhase)
    private var phase
    let withNote: Bool

    var body: some View {
        NavigationStack {
            Form {
                if let profile = viewModel.verifiedAudience {
                    ProfileShareDisclosure(profile: profile)
                } else if viewModel.checkingAudience {
                    ProgressView()
                } else {
                    Button(UiMessages.string(.nativeSwiftCommonTryAgain, locale: locale)) {
                        Task { await viewModel.checkAudience() }
                    }
                }
                if withNote { DistributionNoteField(viewModel: viewModel) }
                if viewModel.error != nil {
                    Text(verbatim: UiMessages.string(
                        viewModel.failureMessage(fallback: .nativeSwiftFollowerDistributionUnableToShare),
                        locale: locale
                    ))
                }
            }
            .navigationTitle(UiMessages.string(
                withNote ? .sharedShareWithNote : .nativeSwiftFollowerDistributionShareWithFollowers, locale: locale
            ))
            .task { if withNote { await viewModel.loadRecipientLimit() } }
            .task(id: phase) {
                viewModel.invalidateAudience()
                if phase == .active { await viewModel.checkAudience() }
            }
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button(UiMessages.string(.commonCancel, locale: locale)) {
                        viewModel.invalidateAudience()
                        dismiss()
                    }
                    .disabled(viewModel.isSharing)
                }
                ToolbarItem(placement: .confirmationAction) {
                    Button(UiMessages.string(.nativeSwiftFollowerDistributionShareWithFollowers, locale: locale)) {
                        Task {
                            if await viewModel.confirmShare(withNote: withNote) { dismiss() }
                        }
                    }
                    .disabled(viewModel.verifiedAudience == nil || viewModel.isSharing || viewModel.checkingAudience ||
                        (withNote && (viewModel.trimmedNote == nil || !viewModel.noteFits)))
                }
            }
        }
        .interactiveDismissDisabled(viewModel.isSharing || viewModel.checkingAudience)
    }
}
