import Observation
import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

enum CommunityBrowseSort: String, CaseIterable {
    case discovery, members, name

    var title: UiMessageKey {
        switch self {
        case .discovery: .extractedCommunitiesCommunityFiltersDiscovery
        case .members: .extractedCommunitiesCommunityFiltersMostMembersE7693c16
        case .name: .extractedCommunitiesCommunityFiltersNameAzCc664106
        }
    }
}

@Observable
@MainActor
final class CommunityBrowseViewModel {
    var query = ""
    private(set) var sort = CommunityBrowseSort.discovery
    private(set) var submittedQuery: String?
    private(set) var state: CommunitySurfaceState = .idle
    private(set) var pagination = CursorPaginationState<CommunityBrowseItem>()

    var rows: [CommunityBrowseItem] {
        pagination.items
    }

    let client: APIClient?

    var imageConfig: AppConfig {
        AppConfig(
            baseURL: client?.baseURL ?? AppConfig.shared.baseURL,
            imageBaseURL: client?.imageBaseURL ?? AppConfig.shared.imageBaseURL
        )
    }

    let filterQueue: ProductEventQueue

    init(client: APIClient?, isSignedIn: Bool = false) {
        filterQueue = ProductEventQueue(client: isSignedIn ? client : nil)
        self.client = client
    }

    func load() async {
        await search(query: query)
    }

    func changeSort(to value: CommunityBrowseSort) async {
        guard sort != value else { return }
        sort = value
        filterQueue.enqueue(ProductEvent(feed: .communities, filter: .sort, value: value.rawValue))
        await search(query: query)
    }

    func search(query: String) async {
        self.query = query
        submittedQuery = query.trimmedOrNil
        pagination.reset()
        await loadNextPage()
    }

    func loadNextPage() async {
        guard let request = pagination.beginNextPage() else { return }
        state = .loading
        guard let client else {
            pagination.complete(request, items: [], endCursor: nil, hasNextPage: false)
            state = .loaded
            return
        }
        do {
            let response: CommunitiesSearchResponse = try await client.send(
                .communities(query: submittedQuery, after: request.cursor, limit: 25, sort: sort.rawValue)
            )
            let bannedIDs = Set(response.activeBanCommunityIds ?? [])
            let newRows: [CommunityBrowseItem] = response.results.compactMap { result in
                guard let community = response.communities[result.id] else { return nil }
                let metrics = response.communityMetrics?[result.id]
                return CommunityBrowseItem(
                    id: community.id,
                    title: community.name,
                    detail: community.markdown ?? community.slug,
                    metrics: .count(metrics?.memberCount ?? 0, item: "member"),
                    provenance: community.provenance,
                    staffProvenance: community.staffProvenance,
                    profileImagePlacement: community.profileImagePlacement,
                    hasActiveBan: bannedIDs.contains(community.id)
                )
            }
            guard pagination.complete(
                request,
                items: newRows,
                endCursor: response.pageInfo.endCursor,
                hasNextPage: response.pageInfo.hasNextPage
            ) else { return }
            let latest = Dictionary(newRows.map { ($0.id, $0) }, uniquingKeysWith: { _, new in new })
            pagination.replaceItems(pagination.items.map { latest[$0.id] ?? $0 })
            state = .loaded
        } catch let error as VouchaError {
            guard pagination.fail(request, error: error) else { return }
            state = .error(UiMessage(.nativeSwiftCommunityStatusUnableToLoadCommunities))
        } catch {
            guard pagination.fail(request, error: .unexpected(error.localizedDescription)) else { return }
            state = .error(UiMessage(.nativeSwiftCommunityStatusUnableToLoadCommunities))
        }
    }
}
