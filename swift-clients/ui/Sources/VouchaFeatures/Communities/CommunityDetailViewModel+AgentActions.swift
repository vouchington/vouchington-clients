import Foundation
import VouchaAPI
import VouchaLocalization
import VouchaModels

private struct CommunityAgentPromptTestResult: Decodable {
    let flagged: Bool
}

extension CommunityDetailViewModel {
    var canMutateCommunityAgentPrompt: Bool {
        state != .loading && !agentPromptWorkspace.isCreating && !agentPromptWorkspace.isLoading
    }

    func enableCommunityAiAgent(agentSlug: String) async {
        let agentSlug = agentSlug.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !agentSlug.isEmpty else { return }
        await perform(
            .enableCommunityAiAgent(idOrSlug: slug, agentSlug: agentSlug),
            success: UiMessage(.nativeSwiftCommunityStatusEnabledAiAgent)
        )
    }

    func disableCommunityAiAgent(agentSlug: String) async {
        let agentSlug = agentSlug.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !agentSlug.isEmpty else { return }
        await perform(
            .disableCommunityAiAgent(idOrSlug: slug, agentSlug: agentSlug),
            success: UiMessage(.nativeSwiftCommunityStatusDisabledAiAgent)
        )
    }

    func createCommunityAgentPrompt(
        prompt: String,
        modelName: String? = nil,
        modelProvider: String? = nil
    ) async {
        guard canMutateCommunityAgentPrompt else { return }
        if await agentPromptWorkspace.create(prompt: prompt, modelName: modelName, modelProvider: modelProvider) {
            statusMessage = UiMessage(.nativeSwiftCommunityStatusCreatedAgentPrompt)
        }
    }

    func deleteCommunityAgentPrompt(promptId: String) async {
        let promptId = promptId.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !promptId.isEmpty else { return }
        guard canMutateCommunityAgentPrompt, canDeleteAgentPrompt(promptId) else { return }
        let revision = agentPromptWorkspace.revision
        if await perform(
            .deleteCommunityAgentPrompt(idOrSlug: slug, promptId: promptId),
            success: UiMessage(.nativeSwiftCommunityStatusDeletedAgentPrompt),
            onCommit: { discardAutomodSimulation(ofRule: promptId) }
        ) {
            agentPromptWorkspace.acknowledgeDeletion(promptId, ifCurrent: revision)
            await agentPromptWorkspace.reload(ifCurrent: revision)
        }
    }

    func updateCommunityAgentPrompt(promptId: String) async {
        let promptId = promptId.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !promptId.isEmpty else { return }
        guard canMutateCommunityAgentPrompt else { return }
        if agentPromptWorkspace.refuseClearedPrompt(promptId) {
            // An earlier update's success would read as this one's.
            if statusMessage == UiMessage(.nativeSwiftCommunityStatusUpdatedAgentPrompt) { statusMessage = nil }
            return
        }
        guard let edit = agentPromptEdit(promptId) else { return }
        let save = agentPromptWorkspace.beginSave(edit, for: promptId)
        let saved = await perform(
            .updateCommunityAgentPrompt(idOrSlug: slug, promptId: promptId, edit: edit),
            success: UiMessage(.nativeSwiftCommunityStatusUpdatedAgentPrompt),
            onCommit: { discardAutomodSimulation(ofRule: promptId) }
        )
        agentPromptWorkspace.endSave(save, saved: saved)
        if saved, !agentPromptWorkspace.isClosed { await agentPromptWorkspace.reload() }
    }

    func allocateCommunityAgentPrompt(promptId: String) async {
        let promptId = promptId.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !promptId.isEmpty else { return }
        guard canMutateCommunityAgentPrompt, canOwnAgentPrompt(promptId) else { return }
        let revision = agentPromptWorkspace.revision
        if await perform(
            .allocateCommunityAgentPromptSlot(idOrSlug: slug, promptId: promptId),
            success: UiMessage(.nativeSwiftCommunityStatusAllocatedAgentPrompt)
        ) {
            await agentPromptWorkspace.reload(ifCurrent: revision)
        }
    }

    func deallocateCommunityAgentPrompt(promptId: String) async {
        let promptId = promptId.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !promptId.isEmpty else { return }
        guard canMutateCommunityAgentPrompt, canOwnAgentPrompt(promptId) else { return }
        let revision = agentPromptWorkspace.revision
        if await perform(
            .deallocateCommunityAgentPromptSlot(idOrSlug: slug, promptId: promptId),
            success: UiMessage(.nativeSwiftCommunityStatusDeallocatedAgentPrompt)
        ) {
            await agentPromptWorkspace.reload(ifCurrent: revision)
        }
    }

    @discardableResult
    func testCommunityAgentPrompt(
        promptId: String,
        text: String,
        saveForTraining: Bool? = nil,
        expectedFlagged: Bool? = nil
    ) async -> Bool? {
        let promptId = promptId.trimmingCharacters(in: .whitespacesAndNewlines)
        let text = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !promptId.isEmpty, !text.isEmpty, let client else { return nil }
        guard canMutateCommunityAgentPrompt else { return nil }
        state = .loading
        do {
            let result: CommunityAgentPromptTestResult = try await client.send(
                .testCommunityAgentPrompt(
                    idOrSlug: slug,
                    promptId: promptId,
                    text: text,
                    saveForTraining: saveForTraining,
                    expectedFlagged: expectedFlagged
                )
            )
            statusMessage = UiMessage(.nativeSwiftCommunityStatusTestedAgentPrompt)
            await load()
            return result.flagged
        } catch {
            state = .error(UiMessage(.nativeSwiftCommunityStatusActionFailed))
            return nil
        }
    }

    func recordCommunityAutomodFeedback(
        sourceKey: String,
        outcome: CommunityAutomodFeedbackOutcome,
        action: CommunityAutomodFeedbackAction,
        reasonCode: String? = nil,
        note: String? = nil
    ) async {
        let sourceKey = sourceKey.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !sourceKey.isEmpty, let client else { return }
        state = .loading
        do {
            let response: CommunityAutomodFeedbackResponse = try await client.send(
                .recordCommunityAutomodFeedback(
                    idOrSlug: slug,
                    sourceKey: sourceKey,
                    outcome: outcome,
                    action: action,
                    reasonCode: reasonCode?.trimmedOrNil,
                    note: note?.trimmedOrNil
                )
            )
            // The label is saved either way, but a reinstate can leave the post removed or waiting for approval.
            let saysWherePostWent = action == .reinstate
                && (!response.appliedAction || response.returnedToQueue == true)
            statusMessage = UiMessage(
                saysWherePostWent
                    ? reinstateMessageKey(response)
                    : .nativeSwiftCommunityStatusRecordedAutomodFeedback
            )
            await load()
        } catch {
            state = .error(UiMessage(.nativeSwiftCommunityStatusActionFailed))
        }
    }

    func loadCommunityAutomodRecentActions(limit: Int = 10) async {
        await loadInitialCommunityAutomodActions(limit: limit)
    }
}
