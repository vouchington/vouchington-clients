import VouchaModels

extension CommunityDetailViewModel {
    private func ownsAgentPrompt(_ id: String) -> Bool {
        guard let currentUserId,
              let prompt = agentPromptWorkspace.pagination.items.first(where: { $0.id == id }),
              let creator = prompt.createdById else { return false }
        return creator == currentUserId
    }

    func canOwnAgentPrompt(_ id: String) -> Bool {
        ownsAgentPrompt(id)
    }

    /// Only the selected rule has edits. Text needs `canEditText`; the action needs a moderator.
    /// `nil` when neither would change.
    func agentPromptEdit(_ id: String) -> CommunityAgentPromptEdit? {
        let workspace = agentPromptWorkspace
        guard id == workspace.selectedPromptId, let prompt = workspace.selectedPrompt else { return nil }
        return prompt.edit(
            text: workspace.editedPrompt ?? "",
            action: canModerateCommunity ? workspace.editedAction : nil
        )
    }

    /// A cleared box can be submitted too, so that the person is told why it is not saved.
    func canUpdateAgentPrompt(_ id: String) -> Bool {
        agentPromptEdit(id) != nil || agentPromptWorkspace.isPromptCleared(id)
    }

    func canDeleteAgentPrompt(_ id: String) -> Bool {
        guard agentPromptWorkspace.pagination.items.contains(where: { $0.id == id }) else { return false }
        return isAdministrator || communityDetail?.membership?.role == .owner
            || (ownsAgentPrompt(id) && communityDetail?.membership != nil)
    }
}
