import Foundation
import VouchaAPI
import VouchaLocalization
import VouchaModels

extension CommunityDetailViewModel {
    func chooseSimulationRule(_ promptId: String) {
        let promptId = promptId.trimmingCharacters(in: .whitespacesAndNewlines)
        guard promptId != simulationRuleId else { return }
        simulationRuleId = promptId
        automodSimulation = nil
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
            if simulationRuleId == promptId {
                automodSimulation = result
                statusMessage = UiMessage(.nativeSwiftCommunityStatusSimulatedAutomod)
            }
            state = .loaded
        } catch {
            state = simulationRuleId == promptId
                ? .error(UiMessage(.nativeSwiftCommunityStatusActionFailed))
                : .loaded
        }
    }
}
