import SwiftUI
import VouchaLocalization

extension CommunityAgentAndAutomodControls {
    func actionButton(
        _ title: UiMessageKey,
        systemImage: String,
        action: @escaping () -> Void
    ) -> some View {
        Button(UiMessages.string(title, locale: nativeUiLocale), systemImage: systemImage) {
            guard isSignedIn else {
                showSignIn()
                return
            }
            action()
        }
    }

    var selectedRuleText: some View {
        let prompts = viewModel.agentPromptWorkspace
        return LabeledContent(UiMessages.string(.nativeSwiftCommunitiesPromptText, locale: nativeUiLocale)) {
            if let rule = prompts.selectedPrompt, rule.canEditText {
                VStack(alignment: .leading) {
                    TextField(
                        UiMessages.string(.nativeSwiftCommunitiesPromptText, locale: nativeUiLocale),
                        text: Binding(get: { prompts.shownPrompt }, set: { prompts.typePrompt($0, for: rule.id) }),
                        axis: .vertical
                    )
                    .textFieldStyle(.roundedBorder)
                    .accessibilityIdentifier("community-agent-prompt-text")
                    .id(rule.id)
                    if prompts.showsPromptRequired {
                        Text(verbatim: UiMessages.string(
                            .extractedCommunitiesCommunityAgentPromptFormPromptIsRequiredF7f8a443,
                            locale: nativeUiLocale
                        ))
                        .foregroundStyle(.red)
                        .accessibilityIdentifier("community-agent-prompt-text-required")
                    }
                }
            } else {
                Text(verbatim: UiMessages.string(
                    prompts.selectedPrompt.map { .verbatim($0.prompt) } ?? .message(.nativeSwiftCommunityRowsNone),
                    locale: nativeUiLocale
                ))
            }
        }
    }

    @ViewBuilder var selectedRuleActionPicker: some View {
        if viewModel.canModerateCommunity, let rule = viewModel.agentPromptWorkspace.selectedPrompt {
            CommunityRuleActionPicker(
                action: Binding(
                    get: { viewModel.agentPromptWorkspace.editedAction ?? rule.automodAction },
                    set: { viewModel.agentPromptWorkspace.editedAction = $0 }
                ),
                identifier: "community-agent-prompt-action"
            )
        }
    }

    var promptActions: some View {
        HStack {
            actionButton(.nativeSwiftCommonCreate, systemImage: "plus") {
                Task {
                    await viewModel.createCommunityAgentPrompt(
                        prompt: viewModel.agentPromptWorkspace.draftPrompt,
                        modelName: viewModel.agentPromptWorkspace.draftModelName,
                        modelProvider: viewModel.agentPromptWorkspace.draftModelProvider
                    )
                }
            }
            HStack {
                actionButton(.nativeSwiftCommunityActionsUpdate, systemImage: "pencil") {
                    let selectedId = promptId
                    Task {
                        await viewModel.updateCommunityAgentPrompt(promptId: selectedId)
                    }
                }
                .disabled(isSignedIn && !viewModel.canUpdateAgentPrompt(promptId))
                actionButton(.nativeSwiftCommunityActionsAllocate, systemImage: "person.crop.circle.badge.plus") {
                    let selectedId = promptId
                    Task { await viewModel.allocateCommunityAgentPrompt(promptId: selectedId) }
                }
                .disabled(isSignedIn && !viewModel.canOwnAgentPrompt(promptId))
                actionButton(
                    .nativeSwiftCommunityActionsDeallocate,
                    systemImage: "person.crop.circle.badge.minus"
                ) {
                    let selectedId = promptId
                    Task { await viewModel.deallocateCommunityAgentPrompt(promptId: selectedId) }
                }
                .disabled(isSignedIn && !viewModel.canOwnAgentPrompt(promptId))
                actionButton(.nativeSwiftCommonDelete, systemImage: "trash") {
                    let selectedId = promptId
                    Task { await viewModel.deleteCommunityAgentPrompt(promptId: selectedId) }
                }
                .disabled(isSignedIn && !viewModel.canDeleteAgentPrompt(promptId))
            }
            .disabled(isSignedIn && viewModel.agentPromptWorkspace.selectedPrompt == nil)
        }
        .disabled(isSignedIn && !viewModel.canMutateCommunityAgentPrompt)
    }

}
