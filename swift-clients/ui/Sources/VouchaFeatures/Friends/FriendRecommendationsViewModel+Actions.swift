import Foundation
import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

extension FriendRecommendationsViewModel {
    public func follow(_ recommendation: FriendRecommendation) async {
        await mutate(recommendation, predicate: "follow", endpoint: .followUser(userId: recommendation.id))
    }

    public func dismiss(_ recommendation: FriendRecommendation) async {
        await mutate(
            recommendation,
            predicate: "dismiss_recommendation",
            endpoint: .bookmark(
                entityType: "user",
                entityId: recommendation.id,
                predicate: "dismiss_recommendation"
            )
        )
    }

    private func mutate(
        _ recommendation: FriendRecommendation,
        predicate: String,
        endpoint: Endpoint
    ) async {
        guard mutationTokens[recommendation.id] == nil,
              let index = recommendations.firstIndex(where: { $0.id == recommendation.id })
        else { return }
        let token = UUID()
        mutationTokens[recommendation.id] = token
        tombstones[recommendation.id] = FriendRecommendationTombstone(
            token: token,
            recommendation: recommendation,
            originalIndex: index,
            status: .pending
        )
        mutationErrorMessage = nil
        pagination.remove { $0.id == recommendation.id }

        do {
            let _: EmptyResponse = try await client.send(endpoint)
            guard mutationTokens[recommendation.id] == token,
                  var tombstone = tombstones[recommendation.id],
                  tombstone.token == token
            else { return }
            tombstone.status = .succeeded
            tombstones[recommendation.id] = tombstone
        } catch {
            rollbackMutation(userId: recommendation.id, token: token)
            switch error {
            case VouchaError.api(409, "RELATION_LIMIT_REACHED"),
                 VouchaError.apiMessage(409, "RELATION_LIMIT_REACHED", _):
                mutationErrorMessage = relationLimitMessage(for: error, predicate: predicate)
                    ?? .message(.nativeCommonSomethingWentWrong)
            default:
                mutationErrorMessage = .verbatim(error.localizedDescription)
            }
        }
        if mutationTokens[recommendation.id] == token {
            mutationTokens.removeValue(forKey: recommendation.id)
        }
    }

    private func rollbackMutation(userId: String, token: UUID) {
        guard let tombstone = tombstones[userId], tombstone.token == token else { return }
        tombstones.removeValue(forKey: userId)
        guard !recommendations.contains(where: { $0.id == userId }) else { return }
        var restored = recommendations
        restored.insert(tombstone.recommendation, at: min(tombstone.originalIndex, restored.count))
        pagination.replaceItems(restored)
    }
}
