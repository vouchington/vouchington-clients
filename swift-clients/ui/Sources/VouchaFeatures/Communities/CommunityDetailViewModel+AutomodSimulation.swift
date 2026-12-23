import Foundation
import VouchaAPI
import VouchaLocalization
import VouchaModels

extension CommunityDetailViewModel {
    func chooseSimulationRule(_ promptId: String) {
        let promptId = promptId.trimmingCharacters(in: .whitespacesAndNewlines)
        guard promptId != simulationRuleId else { return }
        simulationRuleId = promptId
        discardAutomodSimulation()
    }

    func discardAutomodSimulation(ofRule promptId: String) {
        if promptId == simulationRuleId { discardAutomodSimulation() }
    }

    /// Drops the shown result and ignores a run still waiting, which described the old choices.
    func discardAutomodSimulation() {
        simulationGeneration += 1
        automodSimulation = nil
        if statusMessage == UiMessage(.nativeSwiftCommunityStatusSimulatedAutomod) {
            statusMessage = nil
        }
    }

    func simulateCommunityAutomod(
        promptId: String,
        prompt: String? = nil,
        timeWindowHours: Int? = nil,
        limit: Int? = nil
    ) async {
        let promptId = promptId.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !promptId.isEmpty, let client, canMutateCommunityAgentPrompt else { return }
        simulationRuleId = promptId
        simulationGeneration += 1
        // Choosing another rule and then this one again must not revive this run.
        let generation = simulationGeneration
        automodSimulation = nil
        statusMessage = nil
        state = .loading
        do {
            let result: CommunityAutomodSimulation = try await client.send(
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
            if generation == simulationGeneration {
                automodSimulation = result
                statusMessage = UiMessage(.nativeSwiftCommunityStatusSimulatedAutomod)
            }
            state = .loaded
        } catch {
            state = generation == simulationGeneration
                ? .error(UiMessage(.nativeSwiftCommunityStatusActionFailed))
                : .loaded
        }
    }
}
