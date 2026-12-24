import SwiftUI
import VouchaAPI
import VouchaCore
import VouchaDesignSystem
import VouchaModels

/// Loads the experience being continued before any form, so a follow-up never loses its series link.
struct ExperienceFollowUpSurface<Composer: View>: View {
    @State
    private var model: ExperienceFollowUpModel
    @ViewBuilder
    let composer: (ExperienceFollowUp) -> Composer

    init(client: APIClient, anchorId: String, @ViewBuilder composer: @escaping (ExperienceFollowUp) -> Composer) {
        _model = State(initialValue: ExperienceFollowUpModel(client: client, anchorId: anchorId))
        self.composer = composer
    }

    var body: some View {
        switch model.state {
        case let .ready(followUp):
            composer(followUp)
        case let .failed(error):
            ErrorStateView(error: error) {
                await model.load()
            }
        case .loading:
            ProgressView()
                .frame(maxWidth: .infinity)
                .task { await model.load() }
        }
    }
}
