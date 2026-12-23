import Foundation
import VouchaModels

extension CommunityAgentPromptWorkspace {
    /// What the selected rule's text field shows.
    var shownPrompt: String {
        editedPrompt ?? selectedPrompt?.prompt ?? ""
    }

    /// Text fields also write back what they already show; that is not an edit.
    func typePrompt(_ text: String, for id: String) {
        guard id == selectedPromptId, text != shownPrompt else { return }
        editedPrompt = text
    }

    func dropEdits() {
        editedAction = nil
        editedPrompt = nil
        sendingPrompt = nil
    }

    /// After a list read, drops an edit that no longer changes anything, including one the person
    /// undid before someone else changed the rule, so an old text is never sent back.
    func reconcileEdits(after shown: CommunityAgentPrompt?) {
        guard let rule = selectedPrompt else { return dropEdits() }
        guard rule.canEditText else {
            editedPrompt = nil
            return
        }
        guard let edited = editedPrompt?.trimmingCharacters(in: .whitespacesAndNewlines),
              let shown, shown.prompt != rule.prompt else { return }
        let wasUndone = edited == shown.prompt && rule.prompt != sendingPrompt
        if edited == rule.prompt || wasUndone { editedPrompt = nil }
    }

    /// The write is committed even when the refresh after it fails, so the cached rule takes it now.
    /// The caller then reloads unless the screen closed, which brings in anything newer.
    func acknowledgeSave(_ edit: CommunityAgentPromptEdit, for id: String) {
        pagination.replaceItems(pagination.items.map { $0.id == id ? $0.applying(edit) : $0 })
        guard selectedPromptId == id else { return }
        if editedAction == edit.automodAction { editedAction = nil }
        if editedPrompt?.trimmingCharacters(in: .whitespacesAndNewlines) == edit.prompt { editedPrompt = nil }
    }
}
