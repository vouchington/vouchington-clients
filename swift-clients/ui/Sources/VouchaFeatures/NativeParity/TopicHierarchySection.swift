import SwiftUI
import VouchaAPI
import VouchaLocalization
import VouchaModels

@Observable
@MainActor
final class TopicHierarchyList {
    let direction: TopicHierarchyDirection
    private let id: String
    private(set) var total: Int?
    private(set) var minimum = false
    private(set) var topics: [NativeGenericEntity] = []
    private(set) var cursor: String?
    private(set) var failed = false
    private(set) var loading = false
    private var seen: Set<String> = []
    private var consumed: Set<String> = []

    init?(_ direction: TopicHierarchyDirection, _ response: NativeTopicDetailResponse) {
        self.direction = direction
        id = response.topic.id
        guard append(response) else { return nil }
    }

    private func append(_ response: NativeTopicDetailResponse) -> Bool {
        let parents = direction == .parents
        guard response.topic.id == id,
              let rows = parents ? response.topicParents : response.topicChildren else { return false }
        let page = parents ? response.topicParentsPageInfo : response.topicChildrenPageInfo
        minimum = response.countsAreMinimum ?? minimum
        total = (parents ? response.topicParentsTotalCount : response.topicChildrenTotalCount) ?? total
        for row in rows where seen.insert(row.id).inserted {
            topics.append(row)
        }
        if let cursor { consumed.insert(cursor) }
        cursor = nil
        if page?.hasNextPage == true, let after = page?.endCursor, !after.isEmpty, !consumed.contains(after) {
            cursor = after
        }
        return true
    }

    func next(client: APIClient) async {
        guard !loading, let cursor else { return }
        loading = true
        failed = false
        defer { loading = false }
        do {
            let response: NativeTopicDetailResponse = try await client.send(
                .topicPage(id: id, direction: direction, after: cursor)
            )
            try Task.checkCancellation()
            failed = !append(response)
        } catch {
            failed = !Task.isCancelled
        }
    }
}

struct TopicHierarchySection: View {
    let list: TopicHierarchyList
    let client: APIClient
    let navigate: ((String) -> Void)?
    @Environment(\.locale) private var locale

    var body: some View {
        VStack(alignment: .leading) {
            HStack {
                Text(UiMessages.string(
                    list.direction == .parents ? .sharedTopicHierarchyParents : .sharedTopicHierarchyChildren,
                    locale: locale
                ))
                if let total = list.total {
                    Text(UiMessages.string(UiMessage(
                        .nativeSwiftRouteSurfaceNumberValue,
                        numberParameters: ["value": Double(total)],
                        cappedNumberParameters: list.minimum ? ["value"] : []
                    ), locale: locale))
                }
            }
            .font(.headline)
            ForEach(list.topics, id: \.id) { topic in
                let path = NativeRouteSurfaceViewModel.topicBrowsePath(topic)
                Button(UiMessages.string(.userContent(topic.displayTitle(fallback: topic.id)), locale: locale)) {
                    if let path { navigate?(path) }
                }
                .disabled(navigate == nil || path == nil)
            }
            if list.loading {
                ProgressView()
            } else if list.cursor != nil {
                Button(UiMessages.string(
                    list.failed ? .nativeCommonRetry : .nativeSwiftCommonLoadMore,
                    locale: locale
                )) { Task { await list.next(client: client) } }
            }
        }
    }
}
