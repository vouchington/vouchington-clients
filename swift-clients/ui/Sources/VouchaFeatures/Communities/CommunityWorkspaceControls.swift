import SwiftUI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

struct PersonalCommunityBanButton: View {
    @Environment(\.locale)
    var nativeUiLocale
    let onNavigate: (String) -> Void

    var body: some View {
        Button(UiMessages.string(.nativeSwiftNavigationTitlesBans, locale: nativeUiLocale)) {
            onNavigate("/my/bans")
        }
    }
}

struct CommunityActionRow: View {
    @Environment(\.locale)
    var nativeUiLocale
    @Bindable
    var viewModel: CommunityDetailViewModel
    let isSignedIn: Bool
    let showSignIn: () -> Void
    let onNavigate: (String) -> Void

    var body: some View {
        HStack {
            if isSignedIn, viewModel.communityDetail?.hasActiveBan == true {
                PersonalCommunityBanButton(onNavigate: onNavigate)
            } else if viewModel.summary.isMember {
                Button(UiMessages.string(.nativeSwiftCommunitiesLeave, locale: nativeUiLocale)) {
                    guard isSignedIn else {
                        showSignIn()
                        return
                    }
                    Task { await viewModel.leave() }
                }
            } else if viewModel.summary.canJoin {
                Button(UiMessages.string(.nativeSwiftCommunitiesJoin, locale: nativeUiLocale)) {
                    guard isSignedIn else {
                        showSignIn()
                        return
                    }
                    Task { await viewModel.join() }
                }
            }
            archiveButton
        }
        .buttonStyle(.bordered)
    }

    @ViewBuilder
    private var archiveButton: some View {
        if viewModel.summary.isOwner {
            Button(UiMessages.string(
                viewModel.summary.isArchived ? .nativeSwiftCommonUnarchive : .nativeSwiftCommonArchive,
                locale: nativeUiLocale
            )) {
                guard isSignedIn else {
                    showSignIn()
                    return
                }
                Task {
                    if viewModel.summary.isArchived {
                        await viewModel.unarchive()
                    } else {
                        await viewModel.archive()
                    }
                }
            }
        }
    }
}

struct CommunityTabControls: View {
    @Environment(\.locale)
    var nativeUiLocale
    @Bindable
    var viewModel: CommunityDetailViewModel
    let isSignedIn: Bool
    let showSignIn: () -> Void

    var body: some View {
        if viewModel.selectedTab == .applications {
            VStack(alignment: .leading, spacing: Spacing.sm) {
                if viewModel.isApplicationFormRoute {
                    Text(UiMessages.string(.nativeSwiftCommunitiesCommunityApplication, locale: nativeUiLocale))
                        .font(.headline)
                }
                ForEach(viewModel.applicationQuestions) { question in
                    TextField(
                        UiMessages.string(question.label, locale: nativeUiLocale),
                        text: answerBinding(for: question)
                    )
                    .textFieldStyle(.roundedBorder)
                }
                HStack {
                    TextField(
                        UiMessages.string(.nativeSwiftCommunitiesApplicationMessage, locale: nativeUiLocale),
                        text: $viewModel.applicationMessage
                    )
                    .textFieldStyle(.roundedBorder)
                    Button(UiMessages.string(.nativeSwiftCommonApply, locale: nativeUiLocale)) {
                        guard isSignedIn else {
                            showSignIn()
                            return
                        }
                        Task { await viewModel.apply() }
                    }
                }
            }
            .disabled(isSignedIn && !viewModel.canApply)
        } else if viewModel.selectedTab == .invites {
            VStack(alignment: .leading, spacing: Spacing.sm) {
                HStack {
                    TextField(
                        UiMessages.string(.nativeSwiftCommunitiesEmailOrUsername, locale: nativeUiLocale),
                        text: $viewModel.inviteRecipient
                    )
                    .textFieldStyle(.roundedBorder)
                    Button(UiMessages.string(.nativeSwiftCommunitiesInvite, locale: nativeUiLocale)) {
                        Task { await viewModel.invite() }
                    }
                    .disabled(viewModel.isSubmittingInvite || viewModel.oneTimeInviteCode != nil)
                }
                if let code = viewModel.oneTimeInviteCode {
                    let link = viewModel.oneTimeInviteLink
                    Text(UiMessages.string(
                        link == nil ? .nativeSwiftCommunitiesOneTimeInviteCodeNotice :
                            .extractedCommunitiesInvitationLinkNotice,
                        locale: nativeUiLocale
                    ))
                    Text(verbatim: link?.absoluteString ?? code).textSelection(.enabled)
                    Button(UiMessages.string(.nativeSwiftCommunitiesDismissInviteCode, locale: nativeUiLocale)) {
                        viewModel.dismissInviteCode()
                    }
                }
            }
        }
    }

    private func answerBinding(for question: CommunityApplicationQuestion) -> Binding<String> {
        Binding {
            viewModel.applicationAnswers[question.id]?.bindingText ?? ""
        } set: { value in
            viewModel.applicationAnswers[question.id] = .string(value)
        }
    }
}

private extension CommunityApplicationQuestion {
    var label: UiVerbatimText {
        isRequired
            ? .message(
                .nativeSwiftPresentationValuesRequiredQuestion,
                textParameters: ["question": .verbatim(question)]
            )
            : .verbatim(question)
    }
}
