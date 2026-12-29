import SwiftUI
import VouchaCore
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

extension DirectMessagesSurface {
    @ViewBuilder
    var threadRefreshNotice: some View {
        if viewModel.needsThreadRefresh {
            Text(verbatim: UiMessages.string(.sharedRequestErrorThreadRefresh, locale: nativeUiLocale))
            Button(UiMessages.string(.nativeCommonRetry, locale: nativeUiLocale)) {
                Task { await viewModel.refreshLatestMessages() }
            }
        }
    }

    @ViewBuilder
    var recipientReview: some View {
        if viewModel.participantLoadFailed || viewModel.participantNotice != nil {
            let notice = viewModel.participantNotice ?? .sharedRequestErrorParticipantRefresh
            Text(verbatim: UiMessages.string(notice, locale: nativeUiLocale))
            if viewModel.participantLoadFailed {
                Button(UiMessages.string(.nativeCommonRetry, locale: nativeUiLocale)) {
                    Task { await viewModel.retryParticipants() }
                }
                .disabled(viewModel.isChangingParticipants)
            } else {
                ScrollView {
                    ForEach(viewModel.participants) { row in
                        if let id = row.userId, id != viewModel.currentUserId {
                            Text(verbatim: row.username.map { "@\($0)" }
                                ?? UiMessages.string(.nativeSwiftDirectMessagesMember, locale: nativeUiLocale))
                        }
                    }
                }
                .frame(maxHeight: 100)
            }
        }
    }

    var participantSection: some View {
        DisclosureGroup(UiMessages.string(.nativeSwiftDirectMessagesParticipants, locale: nativeUiLocale)) {
            ForEach(viewModel.participants, id: \.id) { participant in
                HStack {
                    Avatar(
                        imageURL: AppConfig(
                            baseURL: viewModel.client.baseURL,
                            imageBaseURL: viewModel.client.imageBaseURL
                        ).imageURL(for: participant.profileImagePlacement, width: 96),
                        username: participant.username
                            ?? UiMessages.string(.nativeSwiftDirectMessagesMember, locale: nativeUiLocale)
                    )
                    .accessibilityHidden(true)
                    .accessibilityIdentifier("direct-message-participant-avatar")
                    VStack(alignment: .leading) {
                        Text(verbatim: UiMessages.string(
                            participant.username.map { .verbatim("@\($0)") }
                                ?? .app(UiMessage(.nativeSwiftDirectMessagesMember)),
                            locale: nativeUiLocale
                        ))
                        Text(verbatim: directMessageParticipantRoleLabel(
                            participant.role,
                            locale: nativeUiLocale
                        ))
                        .font(Typography.caption)
                        .foregroundStyle(Colors.secondaryLabel)
                    }
                    Spacer()
                    participantRemovalButton(userId: participant.userId)
                        .disabled(viewModel.isChangingParticipants)
                }
            }
            if viewModel.canAddParticipants {
                participantSearchControls
            }
            if viewModel.isOwner {
                participantPolicyPicker
            }
        }
        .padding(.horizontal, Spacing.md)
    }

    @ViewBuilder
    private func participantRemovalButton(userId: String?) -> some View {
        if let userId,
           (viewModel.isOwner && userId != viewModel.currentUserId)
           || (!viewModel.isOwner && userId == viewModel.currentUserId) {
            Button(UiMessages.string(
                userId == viewModel.currentUserId
                    ? .nativeSwiftDirectMessagesLeave
                    : .nativeSwiftDirectMessagesRemove,
                locale: nativeUiLocale
            )) {
                Task {
                    await viewModel.removeParticipant(userId: userId)
                    if userId == viewModel.currentUserId, viewModel.selectedConversationId == nil {
                        await MainActor.run { returnToInbox() }
                    }
                }
            }
        }
    }

    private var participantSearchControls: some View {
        Group {
            TextField(UiMessages.string(.nativeSwiftDirectMessagesSearchUsers, locale: nativeUiLocale), text: Binding(
                get: { composeState.participantQuery },
                set: { composeState.participantQuery = $0 }
            ))
            .onSubmit { Task { await viewModel.searchParticipantUsers(query: composeState.participantQuery) } }
            Button(UiMessages.string(.nativeSwiftCommonSearch, locale: nativeUiLocale)) {
                Task { await viewModel.searchParticipantUsers(query: composeState.participantQuery) }
            }
            ForEach(viewModel.participantUserResults, id: \.id) { user in
                Button(UiMessages.string(directMessageAddTitle(user), locale: nativeUiLocale)) {
                    Task { await viewModel.addParticipant(userId: user.id) }
                }
                .disabled(viewModel.isChangingParticipants)
            }
        }
    }

    private var participantPolicyPicker: some View {
        Picker(
            UiMessages.string(.nativeSwiftDirectMessagesWhoCanAddParticipants, locale: nativeUiLocale),
            selection: Binding(
                get: { viewModel.participantAddPolicy },
                set: { policy in Task { await viewModel.updatePolicy(policy) } }
            )
        ) {
            Text(UiMessages.string(.nativeSwiftDirectMessagesOwnerOnly, locale: nativeUiLocale))
                .tag(ConversationParticipantAddPolicy.ownerOnly)
            Text(UiMessages.string(.nativeSwiftDirectMessagesAllMembers, locale: nativeUiLocale))
                .tag(ConversationParticipantAddPolicy.allMembers)
        }
    }
}

func directMessageParticipantRoleLabel(_ role: String, locale: Locale) -> String {
    UiMessages.string(communityMemberRoleText(role), locale: locale)
}

/// The @username, else a name the response includes, so that two recipients can be told apart.
func directMessageHandle(_ user: PublicUser) -> UiVerbatimText {
    if let username = user.username { return .userContent("@\(username)") }
    let names = [user.displayAccount?.name, user.verifiedDisplayName, user.name]
    return names.lazy.compactMap { $0?.trimmedOrNil }.first.map(UiVerbatimText.userContent)
        ?? .message(.nativeSwiftCommunitiesUnknownRecipient)
}

/// "Add @username". An account known only by a display name is shown by that name, without the "@".
func directMessageAddTitle(_ user: PublicUser) -> UiVerbatimText {
    let handle = directMessageHandle(user)
    let unknown = UiVerbatimText.message(.nativeSwiftCommunitiesUnknownRecipient)
    if user.username == nil, handle != unknown {
        return handle
    }
    return .message(
        .nativeSwiftDirectMessagesAddUser,
        textParameters: ["username": user.username.map(UiVerbatimText.userContent) ?? unknown]
    )
}
