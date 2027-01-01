import VouchaAPI
import VouchaCore
import VouchaModels

extension UserProfileMetrics? {
    func permitsList(_ name: String) -> Bool {
        guard let flags = self?.listsVisible else { return true }
        return flags[name] == true
    }
}

struct NativeUserProfileState {
    var scope: NativeUserProfileScope?
    var header: UserProfileResponse?
    var collection: NativeUserProfileCollection = .none
    var pagination = CursorPaginationState<NativeUserProfilePaginationItem>()
    var shareEpoch: UInt64?
    var withdrawingShareId: String?
    var withdrawalFailed = false
    var withdrawnShares: Set<String> = []
    var trustChoice: ElectionVoteChoice?
    var trustContext: UserTrustContext?
    var trustVoteInFlight = false

    var appendError: VouchaError? {
        pagination.lastError
    }

    var isLoadingMore: Bool {
        pagination.hasLoadedPage && pagination.isLoading
    }
}

struct NativeUserProfilePaginationItem: Identifiable {
    let id: String
}

struct NativeUserProfilePageInfo {
    let hasNextPage: Bool
    let endCursor: String?
}

struct NativeUserProfileCollectionPage {
    let collection: NativeUserProfileCollection
    let pageInfo: NativeUserProfilePageInfo
    var hackerNewsReferences: [String: HackerNewsReferences] = [:]
}

enum NativeUserProfileCollection {
    case none
    case posts([NativeUserProfilePostRow])
    case users([PublicUser])
    case topics([Topic])
    case sources([RssFeedSource])
    case communities([Community])
    case shares([UserProfileShare], UserPrivacyAudience)
    case referralLinks([NativeReferralLink])

    var isEmpty: Bool {
        switch self {
        case .none: true
        case let .posts(items): items.isEmpty
        case let .users(items): items.isEmpty
        case let .topics(items): items.isEmpty
        case let .sources(items): items.isEmpty
        case let .communities(items): items.isEmpty
        case let .shares(items, _): items.isEmpty
        case let .referralLinks(items): items.isEmpty
        }
    }

    var paginationItems: [NativeUserProfilePaginationItem] {
        switch self {
        case .none: []
        case let .posts(items): items.map { .init(id: $0.id) }
        case let .users(items): items.map { .init(id: $0.id) }
        case let .topics(items): items.map { .init(id: $0.id) }
        case let .sources(items): items.map { .init(id: $0.id) }
        case let .communities(items): items.map { .init(id: $0.id) }
        case let .shares(items, _): items.map { .init(id: $0.id) }
        case let .referralLinks(items): items.map { .init(id: $0.id) }
        }
    }

    func appending(_ next: NativeUserProfileCollection) -> NativeUserProfileCollection {
        switch (self, next) {
        case let (.posts(current), .posts(items)):
            .posts(Self.mergePosts(current, items))
        case let (.users(current), .users(items)): .users(Self.mergeLatest(current, items))
        case let (.topics(current), .topics(items)): .topics(Self.mergeLatest(current, items))
        case let (.sources(current), .sources(items)): .sources(Self.merge(current, items))
        case let (.communities(current), .communities(items)): .communities(Self.mergeLatest(current, items))
        case let (.shares(current, _), .shares(items, audience)): .shares(Self.mergeLatest(current, items), audience)
        case let (.referralLinks(current), .referralLinks(items)): .referralLinks(Self.merge(current, items))
        case (.none, _): next
        default: next
        }
    }

    private static func mergePosts(
        _ current: [NativeUserProfilePostRow], _ next: [NativeUserProfilePostRow]
    ) -> [NativeUserProfilePostRow] {
        let refreshed = Dictionary(next.map { ($0.id, $0) }, uniquingKeysWith: { first, _ in first })
        return merge(current.map { refreshed[$0.id] ?? $0 }, next)
    }

    private static func mergeLatest<T: Identifiable>(_ current: [T], _ next: [T]) -> [T] {
        let latest = Dictionary(next.map { ($0.id, $0) }, uniquingKeysWith: { _, new in new })
        return merge(current, next).map { latest[$0.id] ?? $0 }
    }

    private static func merge<T: Identifiable>(_ current: [T], _ next: [T]) -> [T] where T.ID: Hashable {
        var seen = Set(current.map(\.id))
        return current + next.filter { seen.insert($0.id).inserted }
    }
}

enum NativeUserProfilePostRow: Identifiable {
    case root(Post)
    case comment(comment: Post, root: Post)

    var id: String {
        post.id
    }

    var post: Post {
        switch self {
        case let .root(post): post
        case let .comment(comment, _): comment
        }
    }

    static func hydrated(post: Post, posts: [String: Post]) -> NativeUserProfilePostRow? {
        guard post.postType == .comment else { return .root(post) }
        guard let rootId = post.rootId,
              let root = posts[rootId],
              root.postType != .comment
        else { return nil }
        return .comment(comment: post, root: root)
    }
}
