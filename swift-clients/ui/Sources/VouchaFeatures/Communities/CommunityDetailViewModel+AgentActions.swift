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
            success: UiMessage(.nativeSwiftCommunityStatusDeletedAgentPrompt)
        ) {
            agentPromptWorkspace.acknowledgeDeletion(promptId, ifCurrent: revision)
            await agentPromptWorkspace.reload(ifCurrent: revision)
        }
    }

    func updateCommunityAgentPrompt(promptId: String, prompt: String) async {
        let promptId = promptId.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !promptId.isEmpty else { return }
        guard canMutateCommunityAgentPrompt, let edit = agentPromptEdit(promptId, text: prompt) else { return }
        let revision = agentPromptWorkspace.revision
        let chosen = agentPromptWorkspace.editedAction
        if await perform(
            .updateCommunityAgentPrompt(idOrSlug: slug, promptId: promptId, edit: edit),
            success: UiMessage(.nativeSwiftCommunityStatusUpdatedAgentPrompt)
        ) {
            let refreshed = await agentPromptWorkspace.reload(ifCurrent: revision)
            if refreshed, agentPromptWorkspace.selectedPromptId == promptId,
               agentPromptWorkspace.editedAction == chosen {
                agentPromptWorkspace.editedAction = nil
            }
        }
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
        guard !sourceKey.isEmpty else { return }
        await perform(
            .recordCommunityAutomodFeedback(
                idOrSlug: slug,
                sourceKey: sourceKey,
                outcome: outcome,
                action: action,
                reasonCode: reasonCode?.trimmedOrNil,
                note: note?.trimmedOrNil
            ),
            success: UiMessage(.nativeSwiftCommunityStatusRecordedAutomodFeedback)
        )
    }

    func loadCommunityAutomodRecentActions(limit: Int = 10) async {
        await loadInitialCommunityAutomodActions(limit: limit)
    }

    func simulateCommunityAutomod(
        promptId: String,
        prompt: String? = nil,
        timeWindowHours: Int? = nil,
        limit: Int? = nil
    ) async {
        let promptId = promptId.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !promptId.isEmpty, let client, canMutateCommunityAgentPrompt else { return }
        automodSimulation = nil
        statusMessage = nil
        state = .loading
        do {
            automodSimulation = try await client.send(
                .simulateCommunityAutomod(
                    idOrSlug: slug,
                    body: CommunityAutomodSimulationBody(
                        promptId: promptId,
                        prompt: prompt?.trimmedOrNil,
                        timeWindowHours: timeWindowHours,
                        limit: limit
                    )
                )
            )
            statusMessage = UiMessage(.nativeSwiftCommunityStatusSimulatedAutomod)
            state = .loaded
        } catch {
            state = .error(UiMessage(.nativeSwiftCommunityStatusActionFailed))
        }
    }
}
