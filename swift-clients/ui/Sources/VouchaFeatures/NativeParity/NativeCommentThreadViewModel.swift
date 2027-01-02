import Foundation
import Observation
import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

public enum NativeCommentThreadSort: String, CaseIterable, Sendable {
    case new, best
}

public struct NativeCommentThreadNode: Identifiable, Sendable {
    public let post: Post
    public let children: [NativeCommentThreadNode]

    public var id: String {
        post.id
    }

    public init(post: Post, children: [NativeCommentThreadNode] = []) {
        self.post = post
        self.children = children
    }
}

@Observable
@MainActor
public final class NativeCommentThreadViewModel {
    // Keep every page on the route that issued its cursor. Loaded post state uses the canonical ID.
    let rootIdOrSlug: String
    public var rootPostId: String {
        rootPost?.id ?? rootIdOrSlug
    }

    public let currentUserId: String?
    public let isSignedIn: Bool
    public var sort: NativeCommentThreadSort = .new {
        didSet {
            if oldValue != sort {
                rebuildCommentTree()
            }
        }
    }

    public internal(set) var threadState: LoadState = .idle
    public internal(set) var ancestorState: LoadState = .idle
    public internal(set) var focusedState: LoadState = .idle
    public internal(set) var authorAside: PostAuthorAside?
    var threadEpoch: UInt64?
    var readBookmark = PostReadBookmark()
    var reviewEdit: ReviewExperienceEdit?
    var reviewLinkedExperiences: [ReviewLinkedExperience] = []
    var deletionRefusal: UiVerbatimText?
    var deletionOutcome: PostDeletionResponse.Outcome?
    var didDeleteRoot = false
    var deletingPost = false
    public internal(set) var rootPost: Post?
    /// Community review hides voting, saving and discussion for both authors and moderators.
    public internal(set) var communityReviewState: CommunityReviewState?
    var communityRejectionReason: String?
    public internal(set) var ancestorPosts: [Post] = []
    public var focusedCommentId: String?
    public internal(set) var commentTree: [NativeCommentThreadNode] = []
    let commentReveals = CommentReveals()
    public internal(set) var collapsedCommentIds: Set<String> = []
    public internal(set) var postElectionsById: [String: PostElection] = [:]
    public internal(set) var electionVotesById: [String: PostVote] = [:]
    public internal(set) var hackerNewsReferencesByPostId: [String: HackerNewsReferences] = [:]
    public internal(set) var postEmbedsByPostId: [String: UrlEmbed] = [:]
    public internal(set) var usersById: [String: PublicUser] = [:]
    public internal(set) var postMetricsById: [String: PostMetrics] = [:]
    public internal(set) var communitiesById: [String: DecodedJSONValue] = [:]
    public internal(set) var storiesById: [String: Story] = [:]
    public internal(set) var rssFeedItemsById: [String: RssFeedItem] = [:]
    public internal(set) var rssFeedItemElectionsById: [String: RssFeedItemElection] = [:]
    public internal(set) var rssFeedItemThumbnailUrlsById: [String: String] = [:]
    public internal(set) var relatedPostIdsByUrlId: [String: [String]] = [:]
    public internal(set) var storyMemberIdsById: [String: [String]] = [:]
    public internal(set) var storyPostIdsById: [String: [String]] = [:]
    public internal(set) var pinnedPostIds: [String] = []
    public internal(set) var rssFeedItemEmbedsById: [String: UrlEmbed] = [:]
    public var bookmarksByPostId: [String: [String: Bool]] = [:]
    public var voteChoicesByPostId: [String: ElectionVoteChoice] = [:]
    public internal(set) var inFlightVotePostIds: Set<String> = []
    var replyLimit: (draft: UUID, notice: PostingLimitNotice)?
    public var mutationState: LoadState = .idle
    let emailVerificationGate = EmailVerificationGatedMutation()
    let contributionIdentity = ContributionRequestIdentity()

    public internal(set) var inFlightCollapseIds: Set<String> = []
    var subtreePagination: [String: CursorPaginationState<Post>] = [:]
    var collapseOverrides: [String: Bool] = [:]
    var collapseGeneration = 0
    var sessionIsActive = true
    /// A private proof status or mutation can supersede the badge in an older post response.
    var proofRevision = 0
    /// Advances on every edit and delete, so an older read after an edit is dropped.
    var editSequence = 0
    /// Advances on every load, which replaces what a read after an edit would have changed.
    var loadSequence = 0
    let collapseDefaults: UserDefaults
    let client: APIClient?
    let pageEvents: ProductEventQueue
    private(set) var threadVisible = false
    var viewedPostId: String?
    var descendantPosts: [Post] = []
    var descendantPagination = CursorPaginationState<Post>()
    var ancestorPagination = CursorPaginationState<Post>()

    func beginThreadActivation() {
        threadVisible = true
        recordVisiblePost()
    }

    func recordVisiblePost() {
        guard threadVisible, sessionIsActive, !Task.isCancelled, communityReviewState == nil,
              let rootPost, viewedPostId != rootPost.id else { return }
        viewedPostId = rootPost.id
        pageEvents.enqueue(ProductEvent(page: .post, id: rootPost.id))
    }

    func endThreadActivation() {
        threadVisible = false
        viewedPostId = nil
    }

    public init(
        client: APIClient?, rootPostId: String, currentUserId: String? = nil,
        collapseDefaults: UserDefaults = .standard,
        isSignedIn: Bool? = nil
    ) {
        self.client = client
        threadEpoch = client?.sessionEpoch
        rootIdOrSlug = rootPostId
        self.currentUserId = currentUserId
        self.isSignedIn = isSignedIn ?? (currentUserId != nil)
        pageEvents = ProductEventQueue(client: (isSignedIn ?? (currentUserId != nil)) ? client : nil)
        self.collapseDefaults = collapseDefaults
        if !self.isSignedIn {
            collapsedCommentIds = Set(collapseDefaults
                .stringArray(forKey: Self.collapseStorageKey(rootPostId: rootPostId)) ?? [])
        }
    }

    public var collapseStorageKey: String? {
        isSignedIn ? nil : Self.collapseStorageKey(rootPostId: rootIdOrSlug)
    }

    public var isLoading: Bool {
        if case .loading = threadState {
            return true
        }
        if case .loading = ancestorState {
            return true
        }
        if case .loading = focusedState {
            return true
        }
        return false
    }

    public static func collapseStorageKey(rootPostId: String) -> String {
        "comments-collapsed:\(rootPostId)"
    }

}

extension NativeCommentThreadViewModel {
    func normalizedPermalinkTarget(_ targetCommentId: String) -> String? {
        let trimmed = targetCommentId.trimmingCharacters(in: .whitespacesAndNewlines)
        return trimmed.isEmpty ? nil : trimmed
    }

    func loadThreadForBlankPermalinkTarget() async {
        focusedCommentId = nil
        ancestorState = .idle
        focusedState = .idle
        await loadThread()
    }

    func setMissingClientError(includePermalinkStates: Bool) {
        let error = VouchaError.api(statusCode: 0, preconditionCode: nil)
        if includePermalinkStates {
            ancestorState = .error(error)
            focusedState = .error(error)
        }
        threadState = .error(error)
    }

}
