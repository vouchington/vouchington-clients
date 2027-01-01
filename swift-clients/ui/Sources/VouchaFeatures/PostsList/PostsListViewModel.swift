import Observation
import VouchaAPI
import VouchaCore
import VouchaModels

struct LoadedAccount: Equatable {
    let id: String?
}

// MARK: - ViewModel

@Observable
@MainActor
public final class PostsListViewModel {
    var pagination = CursorPaginationState<Post>()
    public var items: [Post] {
        pagination.items
    }

    public var state: LoadState {
        pagination.state
    }

    public var hasMore: Bool {
        pagination.hasMore
    }

    public var hasPaginationError: Bool {
        pagination.lastError != nil
    }

    public internal(set) var myVotesByPostId: [String: ElectionVoteChoice] = [:]
    public internal(set) var savedPostIds: Set<String> = []
    public internal(set) var hiddenPostIds: Set<String> = []
    public internal(set) var postEmbedsByPostId: [String: UrlEmbed] = [:]
    public internal(set) var hackerNewsReferencesByPostId: [String: HackerNewsReferences] = [:]
    /// Who shared a row into the feed, by post id.
    var sharesByPostId: [String: FeedShare] = [:]
    public var sharerNamesByPostId: [String: String] {
        sharesByPostId.mapValues(\.username)
    }

    var requestedCursors: Set<String> = []
    /// Bumped on every reset, so a failed change never rolls back into a later list.
    var listGeneration = 0
    var loadedAccount: LoadedAccount?
    let emailVerificationGate = EmailVerificationGatedMutation()

    var filterReloadTask: Task<Void, Never>?
    public var supportsHackerNewsFilter: Bool {
        feedType == "all"
    }

    public var hasHackerNewsReferences = false {
        didSet {
            guard hasHackerNewsReferences != oldValue else { return }
            if hasHackerNewsReferences, supportsHackerNewsFilter { timeRange = .lastYear }
            filterReloadTask = Task { await reload() }
        }
    }

    /// The backend flag; the filter stays hidden until a request reports references visible.
    public internal(set) var hackerNewsReferencesVisible = false
    /// Bumped per config request; only the newest request may publish its result.
    @ObservationIgnored
    var hackerNewsConfigGeneration = 0

    public var filter: PostFilter = .all {
        didSet {
            filterReloadTask = Task { await reload() }
        }
    }

    /// Feed has a fixed week; ordinary search (`all`) defaults to 30 days.
    var isFeed: Bool {
        feedType != "all"
    }

    /// Selected finite window. `nil` selects the ordinary-search 30-day default.
    public private(set) var timeRange: PostTimeRange?

    var inFlightVotePostIds: Set<String> = []
    var inFlightBookmarkKeys: Set<String> = []

    let client: APIClient
    /// The feed scope path segment, e.g. "any" (default), "follow_users".
    var feedType: String

    public init(client: APIClient, feedType: String = "any", timeRange: PostTimeRange? = nil) {
        self.client = client
        self.feedType = feedType
        self.timeRange = feedType == "all" ? (timeRange == .last30Days ? nil : timeRange) : .lastWeek
    }

    /// Select a finite range (or `nil` for the default). A change drops the cursor and reloads.
    public func selectTimeRange(_ range: PostTimeRange?) async {
        guard !isFeed else { return }
        let range = hasHackerNewsReferences && supportsHackerNewsFilter
            ? (range == nil || range == .allTime ? .lastYear : range)
            : (range == .last30Days ? nil : range)
        guard range != timeRange else { return }
        timeRange = range
        await reload()
    }

    var timeRangeOptions: [PostTimeRange] {
        PostTimeRange.listOptions.filter { !hasHackerNewsReferences || $0 != .allTime }
    }

    var selectedTimeRange: PostTimeRange {
        if hasHackerNewsReferences, supportsHackerNewsFilter,
           timeRange == nil || timeRange == .allTime { return .lastYear }
        return timeRange ?? .last30Days
    }
}
