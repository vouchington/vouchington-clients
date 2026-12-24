import Observation
import VouchaAPI
import VouchaCore
import VouchaModels

enum ExperienceFollowUpState {
    case loading
    case ready(ExperienceFollowUp)
    case failed(VouchaError)
}

@Observable
@MainActor
final class ExperienceFollowUpModel {
    private(set) var state: ExperienceFollowUpState = .loading
    private let client: APIClient
    private let anchorId: String

    init(client: APIClient, anchorId: String) {
        self.client = client
        self.anchorId = anchorId
    }

    func load() async {
        state = .loading
        do {
            let envelope: PostEnvelope = try await client.send(.post(idOrSlug: anchorId))
            guard !Task.isCancelled else { return }
            // As on the web, a post that offers no follow-up here reads as not found.
            state = ExperienceFollowUp(envelope: envelope).map(ExperienceFollowUpState.ready)
                ?? .failed(.api(statusCode: 404, preconditionCode: nil))
        } catch {
            guard !Task.isCancelled else { return }
            state = .failed(error as? VouchaError ?? .api(statusCode: 0, preconditionCode: nil))
        }
    }
}
