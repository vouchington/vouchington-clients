import Observation
import VouchaAPI
import VouchaAuth
import VouchaLocalization
import VouchaModels

/// Follow state for one post's series and one account. A change of either makes a new model,
/// so a late answer only reaches the model that asked.
@Observable
@MainActor
final class ExperienceSeriesFollowModel {
    private(set) var isFollowing = false
    private(set) var isPending = false
    private(set) var isReady = false
    private(set) var errorMessage: UiVerbatimText?
    private let client: APIClient
    private let postId: String

    init(client: APIClient, postId: String) {
        self.client = client
        self.postId = postId
    }

    func load() async {
        guard !isReady else { return }
        let response: EntityBookmarksResponse? = try? await client.send(
            .bookmarks(entityType: "experience_series", entityId: postId)
        )
        guard !Task.isCancelled else { return }
        isFollowing = response?.bookmarks["follow"] == true
        isReady = true
    }

    func toggle() async {
        guard isReady, !isPending else { return }
        let follow = !isFollowing
        isFollowing = follow
        isPending = true
        errorMessage = nil
        do {
            let endpoint: Endpoint = follow
                ? .bookmark(entityType: "experience_series", entityId: postId, predicate: "follow")
                : .unbookmark(entityType: "experience_series", entityId: postId, predicate: "follow")
            let _: EmptyResponse = try await client.send(endpoint)
        } catch {
            isFollowing = !follow
            errorMessage = relationLimitMessage(for: error, predicate: "follow")
                ?? .message(.nativeCommonSomethingWentWrong)
        }
        isPending = false
    }
}
