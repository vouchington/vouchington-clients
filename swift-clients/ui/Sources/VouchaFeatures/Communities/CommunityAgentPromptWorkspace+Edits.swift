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

    func beginSave(_ edit: CommunityAgentPromptEdit, for id: String) -> CommunityRuleSave {
        if edit.prompt != nil { runningTextSaves[id, default: 0] += 1 }
        return CommunityRuleSave(ruleId: id, edit: edit, typed: editedPrompt, closings: closings)
    }

    func endSave(_ save: CommunityRuleSave, saved: Bool) {
        if save.edit.prompt != nil, let running = runningTextSaves[save.ruleId] {
            runningTextSaves[save.ruleId] = running > 1 ? running - 1 : nil
        }
        if saved { acknowledge(save) }
    }

    func dropEdits() {
        editedAction = nil
        editedPrompt = nil
    }

    /// After a list read, drops an edit that no longer changes anything, including one the person
    /// undid before someone else changed the rule, so an old text is never sent back. While the
    /// rule's text is being saved, the edit waits for that save to end.
    func reconcileEdits(after shown: CommunityAgentPrompt?) {
        guard let rule = selectedPrompt else { return dropEdits() }
        guard rule.canEditText else {
            editedPrompt = nil
            return
        }
        guard let editedPrompt, let shown, shown.prompt != rule.prompt,
              runningTextSaves[rule.id] == nil else { return }
        let comparable = CommunityAgentPrompt.comparableText
        let edited = comparable(editedPrompt)
        if edited == comparable(rule.prompt) || edited == comparable(shown.prompt) { self.editedPrompt = nil }
    }

    /// The write is committed even when the refresh after it fails, so the cached rule takes it now,
    /// unless the rows were read after the screen closed and may be newer. An edit the person has not
    /// touched since the save started is finished, including a blank box whose text was left out.
    private func acknowledge(_ save: CommunityRuleSave) {
        let edit = save.edit
        if rowsClosings <= save.closings {
            pagination.replaceItems(pagination.items.map { $0.id == save.ruleId ? $0.applying(edit) : $0 })
        }
        guard selectedPromptId == save.ruleId else { return }
        if editedAction == edit.automodAction { editedAction = nil }
        let comparable = CommunityAgentPrompt.comparableText
        if editedPrompt.map(comparable) == save.typed.map(comparable) { editedPrompt = nil }
    }
}

/// One update of a rule, from the request to its answer.
struct CommunityRuleSave {
    let ruleId: String
    let edit: CommunityAgentPromptEdit
    /// What the text box held when the save started.
    let typed: String?
    let closings: Int
}
