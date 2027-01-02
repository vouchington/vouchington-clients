import Foundation
import Observation
import VouchaAPI
import VouchaCore
import VouchaModels

/// A topic's Experience summary and paged list. The two load and fail on their own, as on the web.
@Observable
@MainActor
final class NativeTopicExperiencesViewModel {
    private(set) var summary: [TopicExperienceSummary.Count] = []
    private(set) var summaryState: LoadState = .idle
    private(set) var pagination = CursorPaginationState<TopicExperienceRow>()
    private(set) var timeRange: PostTimeRange

    var searchText = ""
    private(set) var hot = false
    private(set) var search = ""

    private let client: APIClient
    private let onResolved: (String) -> Void
    private var topic = ""
    private(set) var topicId: String?
    private var summaryGeneration = 0
    private var requestedCursors: Set<String> = []

    /// The web applies no age filter until one is chosen.
    init(client: APIClient, timeRange: PostTimeRange = .allTime, onResolved: @escaping (String) -> Void = { _ in }) {
        self.onResolved = onResolved
        self.client = client
        self.timeRange = timeRange
    }

    /// Loads what is not loaded yet. Another topic drops everything held for the last one.
    func show(topic: String) async {
        if topic != self.topic {
            searchText = ""
            search = ""
            hot = false
            self.topic = topic
            topicId = nil
            summary = []
            summaryState = .idle
            summaryGeneration += 1
            resetList()
        }
        if let topicId { onResolved(topicId) }
        let firstPage = pagination.beginInitialPageIfNeeded()
        async let summaryLoad: Void = loadSummaryIfNeeded()
        async let listLoad: Void = load(firstPage)
        _ = await (summaryLoad, listLoad)
    }

    func applyFilters(hot: Bool, queue: ProductEventQueue? = nil) async {
        let text = searchText.trimmingCharacters(in: .whitespacesAndNewlines)
        guard text != search || hot != self.hot else { return }
        search = text
        if hot != self.hot {
            queue?.enqueue(ProductEvent(feed: .posts, filter: .sort, value: hot ? "hot" : "new"))
        }
        self.hot = hot
        resetList()
        await loadMore()
    }

    func select(timeRange: PostTimeRange, queue: ProductEventQueue? = nil) async {
        guard timeRange != self.timeRange else { return }
        queue?.enqueue(ProductEvent(feed: .posts, filter: .timeRange, value: timeRange.rawValue))
        self.timeRange = timeRange
        resetList()
        await loadMore()
    }

    /// The next page, the first page again after it failed, or a failed page once more.
    func loadMore() async {
        await load(pagination.beginNextPage())
    }

    func reloadSummary() async {
        summaryGeneration += 1
        let generation = summaryGeneration
        summaryState = .loading
        do {
            let response: TopicExperienceSummaryResponse = try await client.send(
                .topicExperienceSummary(idOrSlug: topic)
            )
            guard generation == summaryGeneration else { return }
            summary = response.experienceSummary.orderedCounts
            summaryState = .loaded
        } catch {
            guard generation == summaryGeneration else { return }
            summaryState = Task.isCancelled ? .idle : .error(Self.failure(error))
        }
    }

    private func loadSummaryIfNeeded() async {
        guard case .idle = summaryState else { return }
        await reloadSummary()
    }

    private func resetList() {
        pagination.reset()
        requestedCursors = []
    }

    private func load(_ first: CursorPageRequest?) async {
        var next = first
        while let request = next {
            await loadPage(request)
            next = pagination.continueThroughEmptyPage()
        }
    }

    private func loadPage(_ request: CursorPageRequest) async {
        do {
            let id = try await resolvedTopicId()
            guard pagination.isCurrent(request) else { return }
            let query = NativePostBrowseQuery(
                sort: hot ? "hot" : "new", timeRange: timeRange.rawValue, topic: .experienceTopic(id),
                hasHackerNewsReferences: false, postTypes: "experience", search: search.isEmpty ? nil : search,
                limit: 25
            )
            let page: TopicExperiencePage = try await client.nativeBrowsePosts(query, after: request.cursor)
            guard pagination.isCurrent(request) else { return }
            if let cursor = request.cursor { requestedCursors.insert(cursor) }
            let cursor = page.pageInfo.endCursor
            // A missing or already requested cursor cannot advance, so the list ends there.
            let advances = cursor.map { !$0.isEmpty && !requestedCursors.contains($0) } ?? false
            pagination.complete(
                request, items: page.rows, endCursor: cursor, hasNextPage: page.pageInfo.hasNextPage && advances
            )
        } catch {
            if Task.isCancelled {
                pagination.cancel(request)
            } else {
                pagination.fail(request, error: Self.failure(error))
            }
        }
    }

    private func resolvedTopicId() async throws -> String {
        if let topicId { return topicId }
        let requested = topic
        let response: NativeTopicDetailResponse = try await client.send(.topic(id: requested))
        try Task.checkCancellation()
        if requested == topic {
            topicId = response.topic.id
            onResolved(response.topic.id)
        }
        return response.topic.id
    }

    private static func failure(_ error: any Error) -> VouchaError {
        error as? VouchaError ?? .api(statusCode: 0, preconditionCode: nil)
    }
}
