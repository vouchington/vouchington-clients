import Foundation

/// The fields of a rule that an edit changes. A field left `nil` is left out of the request.
public struct CommunityAgentPromptEdit: Equatable, Sendable {
    public let prompt: String?
    public let automodAction: CommunityAutomodActionSetting?

    public init(prompt: String? = nil, automodAction: CommunityAutomodActionSetting? = nil) {
        self.prompt = prompt
        self.automodAction = automodAction
    }
}

public extension CommunityAgentPrompt {
    /// `nil` when there is nothing this viewer can change.
    func edit(text: String, action: CommunityAutomodActionSetting?) -> CommunityAgentPromptEdit? {
        let text = text.trimmingCharacters(in: .whitespacesAndNewlines)
        let newText = canEditText && !text.isEmpty && text != prompt ? text : nil
        let newAction = action.flatMap { $0.isSelectable && $0 != automodAction ? $0 : nil }
        guard newText != nil || newAction != nil else { return nil }
        return CommunityAgentPromptEdit(prompt: newText, automodAction: newAction)
    }
}
