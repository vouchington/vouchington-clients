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

    /// Marks the rule text a write carries; the result ends the mark for that write only.
    func beginSending(_ text: String?) -> Int? {
        guard let text else { return nil }
        textWrites += 1
        sendingPrompt = text
        return textWrites
    }

    func endSending(_ write: Int?) {
        if write == textWrites { sendingPrompt = nil }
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
        guard let editedPrompt, let shown, shown.prompt != rule.prompt else { return }
        let comparable = CommunityAgentPrompt.comparableText
        let edited = comparable(editedPrompt)
        let isBeingWritten = comparable(rule.prompt) == sendingPrompt.map(comparable)
        let wasUndone = edited == comparable(shown.prompt) && !isBeingWritten
        if edited == comparable(rule.prompt) || wasUndone { self.editedPrompt = nil }
    }

    /// The write is committed even when the refresh after it fails, so the cached rule takes it now.
    /// The caller then reloads unless the screen closed, which brings in anything newer.
    func acknowledgeSave(_ edit: CommunityAgentPromptEdit, for id: String) {
        pagination.replaceItems(pagination.items.map { $0.id == id ? $0.applying(edit) : $0 })
        guard selectedPromptId == id else { return }
        if editedAction == edit.automodAction { editedAction = nil }
        let comparable = CommunityAgentPrompt.comparableText
        if editedPrompt.map(comparable) == edit.prompt.map(comparable) {
            editedPrompt = nil
        }
    }
}
