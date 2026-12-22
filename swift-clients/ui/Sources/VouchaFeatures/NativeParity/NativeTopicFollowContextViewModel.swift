import Observation
import VouchaAPI
import VouchaModels

@Observable
@MainActor
final class NativeTopicFollowContextViewModel {
    private(set) var state = TopicFollowerPreviewState()
    private let client: APIClient

    init(client: APIClient) {
        self.client = client
    }

    /// Loads the first page. A nil viewer is signed out, which the endpoint does not serve.
    func load(topicId: String, viewerId: String?) async {
        state.activate(viewerId.map { TopicFollowerPreviewState.Key(topicId: topicId, viewerId: $0) })
        guard !state.hasPage else { return }
        await request()
    }

    /// Continues from the stored cursor, or retries whichever page failed.
    func keepLooking() async {
        await request()
    }

    private func request() async {
        guard let request = state.beginRequest() else { return }
        do {
            let response: TopicFollowContextResponse = try await client.send(
                .topicFollowContext(idOrSlug: request.topicId, after: request.after)
            )
            state.finish(request, with: response)
        } catch {
            if Task.isCancelled {
                state.cancel(request)
            } else {
                state.fail(request)
            }
        }
    }
}
