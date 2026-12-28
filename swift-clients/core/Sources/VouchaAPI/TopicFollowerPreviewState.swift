import VouchaModels

/// The followed people shown on one topic for one viewer. Every response is applied through the
/// request that asked for it, so an answer for an earlier topic or viewer is dropped.
public struct TopicFollowerPreviewState: Sendable {
    public struct Key: Equatable, Sendable {
        public let topicId: String
        // periphery:ignore - compared only through the synthesized Equatable conformance
        public let viewerId: String

        public init(topicId: String, viewerId: String) {
            self.topicId = topicId
            self.viewerId = viewerId
        }
    }

    public struct Request: Sendable {
        public let topicId: String
        public let after: String?
        fileprivate let generation: Int
    }

    /// The most people shown once continuation pages are merged, matching web.
    public static let previewSize = 5

    public private(set) var key: Key?
    public private(set) var users: [PublicUser] = []
    public private(set) var total = 0
    /// Only the first page can report an exact total.
    public private(set) var totalIsExact = true
    /// The signal groups of the first page. Continuation pages carry empty ones.
    public private(set) var positive: UserTrustContextGroup?
    public private(set) var negative: UserTrustContextGroup?
    public private(set) var nextCursor: String?
    public private(set) var hasPage = false
    public private(set) var isLoading = false
    public private(set) var hasFailed = false
    private var generation = 0

    public init() {}

    /// Hidden while nothing is known, and when the server says exactly nobody.
    public var isVisible: Bool {
        guard hasPage else { return hasFailed }
        return !totalIsExact || total > 0 || (positive?.total ?? 0) > 0 || (negative?.total ?? 0) > 0
    }

    /// Only an exact total says how many followers the list leaves out.
    public var followerOverflow: Int {
        totalIsExact ? UserTrustContextGroup.overflow(total: total, listed: users.count) : 0
    }

    public var shownCount: Int {
        totalIsExact ? total : max(total, users.count)
    }

    public var canKeepLooking: Bool {
        hasPage && !totalIsExact && nextCursor != nil && users.count < Self.previewSize
    }

    /// Switches to another topic or viewer, discarding what belonged to the previous one.
    public mutating func activate(_ newKey: Key?) {
        guard newKey != key else { return }
        let nextGeneration = generation + 1
        self = Self()
        generation = nextGeneration
        key = newKey
    }

    /// The first page until one has arrived, then the next continuation.
    public mutating func beginRequest() -> Request? {
        guard let key, !isLoading, !hasPage || canKeepLooking else { return nil }
        generation += 1
        isLoading = true
        return Request(topicId: key.topicId, after: hasPage ? nextCursor : nil, generation: generation)
    }

    public mutating func finish(_ request: Request, with response: TopicFollowContextResponse) {
        guard request.generation == generation else { return }
        let page = response.followingTopicFollowers
        isLoading = false
        hasFailed = false
        nextCursor = page.nextCursor
        guard hasPage else {
            hasPage = true
            users = Self.merging([], page.users)
            total = page.total
            totalIsExact = page.totalIsExact
            positive = response.positiveByFollowing
            negative = response.negativeByFollowing
            return
        }
        // Keep vote membership and totals from the first page, but honor newer user placements.
        positive = positive?.refreshingUsers(from: page.users)
        negative = negative?.refreshingUsers(from: page.users)
        let merged = Self.merging(users, page.users)
        // Suffix totals are never summed; the largest observation is still a lower bound.
        total = max(total, page.total, merged.count)
        users = Array(merged.prefix(Self.previewSize))
    }

    public mutating func fail(_ request: Request) {
        guard request.generation == generation else { return }
        isLoading = false
        hasFailed = true
    }

    public mutating func cancel(_ request: Request) {
        guard request.generation == generation else { return }
        isLoading = false
    }

    private static func merging(_ current: [PublicUser], _ next: [PublicUser]) -> [PublicUser] {
        var result = current
        for user in next {
            if let index = result.firstIndex(where: { $0.id == user.id }) {
                result[index] = user
            } else {
                result.append(user)
            }
        }
        return result
    }
}

public extension UserTrustContextGroup {
    /// People counted but not listed. An empty list shows its empty line instead.
    var overflow: Int {
        Self.overflow(total: total, listed: users.count)
    }

    internal static func overflow(total: Int, listed: Int) -> Int {
        listed > 0 ? max(total - listed, 0) : 0
    }
}
