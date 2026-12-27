import SwiftUI
import VouchaAPI
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

struct ExperienceReferralLinks: View {
    @Environment(\.locale)
    private var locale
    let client: APIClient
    let programId: String
    @State
    private var model: ExperienceReferralLinksModel

    init(client: APIClient, programId: String) {
        self.client = client
        self.programId = programId
        _model = State(initialValue: ExperienceReferralLinksModel())
    }

    var body: some View {
        VStack(alignment: .leading, spacing: Spacing.sm) {
            if !model.links.isEmpty {
                Text(UiMessages.string(.nativeSwiftLandingPagesReferralLinks, locale: locale))
                    .font(Typography.headline)
                ForEach(model.links) { link in
                    Link(destination: link.destination) {
                        Text(verbatim: UiMessages.string(.userContent(link.label), locale: locale))
                    }
                }
            }
        }
        .task { await model.load(client: client, programId: programId) }
    }
}

@Observable
@MainActor
final class ExperienceReferralLinksModel {
    struct Row: Identifiable {
        let id: String
        let label: String
        let destination: URL
    }

    private(set) var links: [Row] = []

    func load(client: APIClient, programId: String) async {
        let response: PrioritizedReferralLinksResponse? = try? await client.send(
            .prioritizedReferralLinks(referralProgramId: programId)
        )
        guard !Task.isCancelled else { return }
        links = (response?.links ?? []).compactMap { link in
            guard link.referralProgramId == programId, let url = URL(string: link.url),
                  UrlEmbed.isAllowedSourceURL(url) else { return nil }
            return Row(id: link.id, label: link.label?.trimmedOrNil ?? link.url, destination: url)
        }
    }
}
