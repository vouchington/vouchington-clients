import SwiftUI
import VouchaDesignSystem
import VouchaLocalization

struct CommunityInviteRedemptionSurface: View {
    @Environment(\.locale)
    var nativeUiLocale
    @State
    var viewModel: CommunityInviteRedemptionViewModel
    var isSignedIn = true
    var showSignIn: () -> Void = {}

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.md) {
            EmptyStateView(
                icon: "envelope.open",
                title: .message(.nativeSwiftEmptyStateCommunityInvite),
                message: viewModel.communityName.map {
                    .message(.extractedCommunitiesInvitationJoin, textParameters: ["community": .userContent($0)])
                } ?? (viewModel.byId ? .message(.notificationsKindCommunityInvitationFallback) :
                    .message(.nativeSwiftEmptyStateCommunityInviteMessage, parameters: ["code": viewModel.code]))
            )
            if viewModel.byId, isSignedIn, !viewModel.previewed, !viewModel.unavailable {
                if case .error = viewModel.state {
                    Button(UiMessages.string(.nativeCommonRetry, locale: nativeUiLocale)) {
                        Task { await viewModel.preview() }
                    }
                }
            } else if !viewModel.unavailable, viewModel.statusMessage == nil {
                Button(UiMessages.string(.nativeSwiftCommunitiesRedeemInvite, locale: nativeUiLocale)) {
                    guard isSignedIn else {
                        showSignIn()
                        return
                    }
                    Task { await viewModel.redeem() }
                }
                .buttonStyle(.borderedProminent)
                .disabled(isSignedIn && !viewModel.canDecide)
                if isSignedIn, viewModel.byId {
                    Button(UiMessages.string(.settingsHouseholdInvitationsDecline, locale: nativeUiLocale)) {
                        Task { await viewModel.redeem(accept: false) }
                    }
                    .disabled(!viewModel.canDecide)
                }
            }
            stateText(viewModel.state, locale: nativeUiLocale)
            if let status = viewModel.statusMessage {
                Text(UiMessages.string(status, locale: nativeUiLocale)).font(Typography.caption)
            }
        }
        .task {
            if isSignedIn { await viewModel.preview() }
        }
    }
}
