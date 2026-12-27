import Observation
import SwiftUI
import VouchaAPI
import VouchaCore
import VouchaDesignSystem
import VouchaLocalization
import VouchaModels

@Observable
@MainActor
final class ExperienceTopicSearch {
    var query = "" {
        didSet { pages.reset() }
    }

    var pages = CursorPaginationState<Topic>()
}

struct ExperienceTopicPicker: View {
    @Environment(\.locale)
    private var locale
    @Bindable
    var viewModel: NativePostComposeViewModel

    var body: some View {
        @Bindable var search = viewModel.topicSearch
        let pages = search.pages
        VStack(alignment: .leading, spacing: Spacing.sm) {
            ForEach(viewModel.experience.topics) { topic in
                HStack {
                    Text(verbatim: topic.name)
                    Button(UiMessages.string(.sharedExperienceTemplateFormRemoveTopic, locale: locale)) {
                        viewModel.removeTopic(topic)
                    }
                }
            }
            if viewModel.experience.topics.count < 5 {
                let primary = viewModel.experience.topics.isEmpty
                let key: UiMessageKey = primary ? .sharedExperienceTemplateFormPrimaryTopic :
                    .sharedExperienceTemplateFormAdditionalTopics
                HStack {
                    TextField(UiMessages.string(key, locale: locale), text: $search.query)
                    Button(UiMessages.string(.nativeSwiftCommonSearch, locale: locale)) {
                        search.pages.reset()
                        Task { await viewModel.loadTopics() }
                    }
                    .disabled(search.query.trimmedOrNil == nil || pages.isLoading)
                }
                if pages.isLoading { ProgressView() }
                if pages.hasLoadedPage, pages.items.isEmpty {
                    Text(UiMessages.string(.nativeSwiftRouteSurfaceNoResults, locale: locale))
                }
                ForEach(pages.items) { topic in
                    Button {
                        viewModel.addTopic(topic)
                        search.query = ""
                    } label: {
                        Text(verbatim: topic.name)
                    }
                    .disabled(!viewModel.acceptsTopic(topic))
                }
                HybridPaginationControl(
                    hasMore: pages.hasMore,
                    isLoading: pages.isLoading,
                    hasError: pages.lastError != nil,
                    loadNextPage: viewModel.loadTopics
                )
            }
        }
    }

}

extension NativePostComposeViewModel {
    func loadTopics() async {
        let search = topicSearch
        guard let query = search.query.trimmedOrNil, let client, let epoch = composeEpoch,
              let request = search.pages.beginNextPage() else { return }
        do {
            let response: TopicSearchResponse = try await client.send(
                .topics(query: query, after: request.cursor), expectedSessionEpoch: epoch
            )
            _ = search.pages.complete(
                request,
                items: response.results.compactMap { response.topics[$0.id] },
                endCursor: response.pageInfo.endCursor,
                hasNextPage: response.pageInfo.hasNextPage
            )
        } catch {
            _ = search.pages.fail(request, error: error as? VouchaError ?? .unexpected(error.localizedDescription))
        }
    }

    func acceptsTopic(_ topic: Topic) -> Bool {
        guard experience.topics.count < 5,
              !experience.topics.contains(where: { $0.id == topic.id }) else { return false }
        guard experience.topics.isEmpty, let required = followUp?.templateKey else { return true }
        return topic.experienceTemplateKey == required.rawValue
    }

    func addTopic(_ topic: Topic) {
        guard acceptsTopic(topic) else { return }
        let template = topic.experienceTemplateKey.flatMap(ExperienceTemplateKey.init(rawValue:))
        experience.topics.append(.init(id: topic.id, name: topic.name, type: topic.topicType, template: template))
        if experience.topics.count == 1, followUp == nil { experienceTemplateKey = template }
    }

    func removeTopic(_ topic: ExperienceDraft.Tag) {
        let primary = experience.topics.first == topic
        experience.topics.removeAll { $0.id == topic.id }
        guard primary else { return }
        if let required = followUp?.templateKey, experience.topics.first?.template != required {
            experience.topics.removeAll()
        }
        if followUp == nil { experienceTemplateKey = experience.topics.first?.template }
    }
}
