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

    /// Text needs `canEditText`; the action needs a moderator. `nil` when neither would change.
    func agentPromptEdit(_ id: String, text: String) -> CommunityAgentPromptEdit? {
        guard let prompt = agentPromptWorkspace.pagination.items.first(where: { $0.id == id }) else { return nil }
        let choosesAction = canModerateCommunity && id == agentPromptWorkspace.selectedPromptId
        return prompt.edit(text: text, action: choosesAction ? agentPromptWorkspace.editedAction : nil)
    }

    func canUpdateAgentPrompt(_ id: String) -> Bool {
        agentPromptEdit(id, text: agentPromptWorkspace.draftPrompt) != nil
    }

    func canDeleteAgentPrompt(_ id: String) -> Bool {
        guard agentPromptWorkspace.pagination.items.contains(where: { $0.id == id }) else { return false }
        return isAdministrator || communityDetail?.membership?.role == .owner
            || (ownsAgentPrompt(id) && communityDetail?.membership != nil)
    }
}
