import Foundation
import Observation
import VouchaAPI
import VouchaLocalization
import VouchaModels

struct NativeIdentityResponse: Decodable {
    let identity: PrivateUser
}

struct NativeProfileResponse: Decodable {
    let profile: Profile
}

@Observable
@MainActor
public final class NativeRouteSurfaceViewModel {
    public internal(set) var rows: [NativeRouteDestinationRow]
    public internal(set) var focusedRssFeedItem: RssFeedItem?
    public internal(set) var focusedRssFeedItemContentHtml: String?
    public internal(set) var focusedRssFeedItemElection: RssFeedItemElection?
    public internal(set) var focusedRssFeedItemBookmarks: [String: Bool] = [:]
    var articleReadBookmark: ArticleReadBookmark?
    public internal(set) var focusedRssFeedItemVote: ElectionVoteChoice?
    var topicPreviewRevision = 0
    var sourceVisitTopicId: String?
    var sourcePreviewTopicId: String?
    var hackerNewsFilterRevision = 0
    var hackerNewsFilterTask: Task<Void, Never>?
    var selectedPostTimeRange: PostTimeRange?
    var hasHackerNewsReferences = false {
        didSet {
            guard hasHackerNewsReferences != oldValue else { return }
            if hasHackerNewsReferences, supportsHackerNewsFilter { selectedPostTimeRange = .lastYear }
            if !hasHackerNewsReferences, oldValue, supportsHackerNewsFilter {
                selectedPostTimeRange = selectedPostTimeRange ?? boundedHackerNewsTimeRange
            }
            hackerNewsFilterRevision += 1
            state = .idle
            hackerNewsFilterTask = Task { await load() }
        }
    }

    /// The backend flag; the filter stays hidden until a request reports references visible.
    public internal(set) var hackerNewsReferencesVisible = false
    /// Bumped per config request; only the newest request may publish its result.
    @ObservationIgnored
    var hackerNewsConfigGeneration = 0

    var profileHackerNewsReferences: [String: HackerNewsReferences] = [:]
    public internal(set) var focusedHackerNewsReferences: HackerNewsReferences?
    public internal(set) var focusedRssFeedItemEmbed: UrlEmbed?
    public internal(set) var bookmarkEmbedsByEntityId: [String: UrlEmbed] = [:]
    var bookmarkRows: [NativeBookmarkRow] = []
    var bookmarkPagination = CursorPaginationState<NativeBookmarkRow>()
    var bookmarkMutationErrorMessage: UiVerbatimText?
    public internal(set) var actions: [NativeRouteSurfaceAction]
    public internal(set) var searchSections: [NativeSearchSection] = []
    public var fediverseProvider: FediverseProviderFilter
    public internal(set) var state: LoadState = .idle
    public internal(set) var myVotesByTopicId: [String: ElectionVoteChoice] = [:]
    var topicParents: TopicHierarchyList?
    var topicChildren: TopicHierarchyList?
    public internal(set) var topicDetailId: String?
    public internal(set) var topicDetailElection: TopicElection?
    public internal(set) var hostnameDetailId: String?
    public internal(set) var hostnameDetailElection: TopicElection?
    public internal(set) var hostnameDetailVote: ElectionVoteChoice?
    var hostnameDetailHostname: NativeHostnameSummary?
    public internal(set) var detailRelationEntityType: String?
    public internal(set) var detailRelationEntityId: String?
    public internal(set) var detailRelationBookmarks: [String: Bool] = [:]
    public internal(set) var detailRelationErrorMessage: UiVerbatimText?
    public internal(set) var detailRelationIsSelfProfile = false
    var userProfile = NativeUserProfileState()
    public internal(set) var detailUserTags: [EntityRelation] = []
    var detailUserTagPagination = CursorPaginationState<EntityRelation>()
    public internal(set) var detailUserTagVotes: [String: EntityRelationVote] = [:]
    var detailReportTarget: NativeDetailReportTarget?
    var detailReportSubmissionState: NativeDetailReportSubmissionState = .idle
    var detailReportSuccessPresented = false
    public internal(set) var detailReportErrorMessage: UiVerbatimText?
    public internal(set) var detailPendingReportReason: String?
    public internal(set) var detailPendingReportNote = ""
    public internal(set) var detailPendingReportTurnstile = false
    public internal(set) var detailShowingReportTurnstile = false
    let emailVerificationGate = EmailVerificationGatedMutation()
    var inFlightVoteTopicIds: Set<String> = []
    var hostnameVoteInFlight = false
    var inFlightUserTagVoteIds: Set<String> = []
    var detailReportOperationGeneration = 0
    var inFlightDetailRelationKeys: Set<String> = []
    var inFlightBookmarkRowIds: Set<String> = []
    var bookmarkDestinationCache: [BookmarkDestinationIdentity: String] = [:]
    var pendingBookmarkDestinations: [BookmarkDestinationIdentity: PendingBookmarkDestination] = [:]
    var bookmarkContextId = UUID()
    var currentBookmarkCollection: NativeBookmarkCollection?
    public internal(set) var fediverseInstancePageInfo: Page<TopicSearchResult>.PageInfo?
    public internal(set) var isLoadingMoreFediverseInstances = false
    public internal(set) var fediverseInstancePaginationErrorMessage: UiVerbatimText?
    var moderationTransparencyBuckets: [ModerationTransparencyBucket] = []
    var moderationTransparencyNextCursor: String?
    var moderationTransparencyIsLoadingOlder = false
    var moderationTransparencyLoadMoreError: UiVerbatimText?
    var moderationTransparencyLoadRevision = 0
    var moderationTransparencyPageRevision = 0
    var moderationTransparencyContinuationToken = 0
    var fediverseInstanceItems: [FediverseInstanceListItem] = []
    var searchWordLimit: Int?
    var searchGeneration = 0
    var searchDraft = ""
    var searchGroup: OmnisearchGroup?
    var webResults = NativeWebResults()
    var openedSearchList: NativeRouteDestinationRow?
    var forwardPagination = CursorPaginationState<NativeForwardRow>()
    var crawlHistoryPagination = CursorPaginationState<NativeForwardRow>()
    var crawlHistoryPrefix: [NativeRouteDestinationRow] = []
    var crawlHistorySuffix: [NativeRouteDestinationRow] = []
    var crawlHistoryEndpoint: NativeCrawlHistoryEndpoint?

    /// Internal links already know the ID. A deep link resolves its slug once before retrying by ID.
    var landingAnalyticsPageId: String?
    var landingAnalyticsRequiresPlan = false
    var interruptedAdminLoadID: UUID?
    var adminAnalytics = NativeAdminAnalytics()
    var pendingLandingAnalytics: NativePendingLandingAnalytics?
    var analyticsPolling = LandingPageAnalyticsPolling()
    var publicLandingResponse: NativePublicLandingPageResponse?
    var publicLandingPage: NativePublicLandingPage? {
        publicLandingResponse?.landingPage
    }

    var productSignalsActive = true
    var productSurfaceVisible = false
    let productQueue: ProductEventQueue
    var openedRssItemId: String?
    var recordedProductSignalKeys: Set<String> = []
    let client: APIClient?
    let destination: NativeRouteDestinationIdentifier?
    let routeMatch: NativeRouteMatch?
    let routeQuery: String?
    let isAdministrator: Bool
    let isStaffViewer: Bool
    let isSignedIn: Bool
    let currentUserId: String?

    public init(
        entry: NativeRouteCatalogEntry,
        client: APIClient?,
        routeMatch: NativeRouteMatch? = nil,
        routeQuery: String? = nil,
        isAdministrator: Bool = false,
        isSiteModerator: Bool = false,
        isSignedIn: Bool = false,
        currentUserId: String? = nil
    ) {
        self.client = client
        productQueue = ProductEventQueue(client: isSignedIn ? client : nil)
        self.routeMatch = routeMatch
        topicDetailId = routeMatch?.loadedTopicId
        landingAnalyticsPageId = routeMatch?.param("landingPageId")
        self.routeQuery = routeQuery
        hasHackerNewsReferences = nativeRouteQueryItems(fromEncodedQuery: routeQuery)[
            "has_hacker_news_references"
        ] == "true"
        self.isAdministrator = isAdministrator
        isStaffViewer = isAdministrator || isSiteModerator
        self.isSignedIn = isSignedIn
        self.currentUserId = currentUserId
        destination = entry.destinationIdentifier == .moderationReviewQueue ? nil : entry.destinationIdentifier
        fediverseProvider = FediverseProviderFilter(routeValue: routeMatch?.queryValue("provider"))
        rows = entry.destinationIdentifier?.nativeRows ?? []
        actions = entry.destinationIdentifier?.nativeActions ?? []
    }

}

enum NativeCrawlHistoryEndpoint {
    case rssFeed(id: String, detailPathPrefix: String)
    case url(String)
}
