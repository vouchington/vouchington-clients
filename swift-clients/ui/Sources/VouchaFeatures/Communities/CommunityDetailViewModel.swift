import Foundation
import Observation
import VouchaAPI
import VouchaCore
import VouchaLocalization
import VouchaModels

@Observable
@MainActor
final class CommunityDetailViewModel {
    var selectedTab: CommunitySurfaceTab {
        didSet {
            guard selectedTab != oldValue else { return }
            dismissInviteCode()
            communityLoadRevision += 1
            rowPagination.invalidateRequestsPreservingPage()
            automodPagination.invalidateRequestsPreservingPage()
            pendingReportPagination.invalidateRequestsPreservingPage()
            modmailPageRequestRevision += 1
            moderationTransparencyContinuationToken += 1
            moderationTransparencyIsLoadingOlder = false
            discardModerationResults()
            // The simulation controls are rebuilt with empty fields, so their result goes too.
            discardAutomodSimulation()
            modmailThreadPagination.reset(items: modmailThreadPagination.items)
            isLoadingMoreModmail = false
            modmailPaginationError = nil
        }
    }

    var applicationDetail: CommunityApplication?
    var isLoadingApplicationDetail = false
    var applicationDetailFailed = false
    var applicationDetailRevision = 0

    var applicationSummaries: [String: CommunityApplicationSummary] = [:]
    var applicationUsers: [String: PublicUser] = [:]
    var applicationRecipientID: String?
    var applicationRecipientChanged = false
    var applicationSubmission = ApplicationSubmission.idle
    var applicationMessage = ""
    var applicationAnswers: [String: DecodedJSONValue] = [:]
    var inviteRecipient = ""
    private(set) var oneTimeInviteCode: String?
    private(set) var oneTimeInviteLink: URL?
    var isSubmittingInvite = false
    @ObservationIgnored
    var inviteOperationRevision = 0

    func dismissInviteCode() {
        inviteOperationRevision += 1
        oneTimeInviteCode = nil
        oneTimeInviteLink = nil
    }

    func showInviteCode(_ code: String, namedRecipient: Bool = false) {
        oneTimeInviteCode = code
        oneTimeInviteLink = namedRecipient ? client?.baseURL.appending(path: "communities/invite").appending(
            component: code
        ) : nil
    }

    var moderationTransparencyRange: ModerationTransparencyRange = .days30
    var moderationTransparencyBuckets: [ModerationTransparencyBucket] = []
    var moderationTransparencyNextCursor: String?
    var moderationTransparencyIsLoadingOlder = false
    var moderationTransparencyLoadMoreError: UiMessage?
    var moderationAnalyticsRows: [NativeRouteDestinationRow] = []
    var moderationResults: [NativeRouteDestinationRow] = []
    var moderationResultsError: UiMessage?
    var moderationQueryPostId = "" {
        didSet {
            guard oldValue != moderationQueryPostId else { return }
            discardModerationResults()
        }
    }

    var automodSimulation: CommunityAutomodSimulation?
    /// The rule a simulation belongs to; a result for any other rule is dropped.
    @ObservationIgnored
    var simulationRuleId = ""
    @ObservationIgnored
    var simulationGeneration = 0
    var banHistory: [CommunityBan] = []
    var activeBans: [CommunityBan] = []
    var banUsers: [String: PublicUser] = [:]
    var banLookupUserId = ""
    var banHistoryCursor: String?
    var activeBansCursor: String?
    var banDetail: CommunityBan?
    var restrictionStatus: CommunityRestrictionStatus = .active
    var banError: UiMessage?
    var activeBansUserId = ""
    var pendingLiftAllUserId: String?
    var isLoadingBans = false
    var isLiftingBans = false
    var banRequestRevision = 0
    var banDetailRevision = 0
    /// Bumped to redraw ban states after the clock ended a ban that was still listed.
    var banStateRevision = 0
    /// The bans behind the Bans tab rows, so those rows can be rebuilt.
    @ObservationIgnored
    var listedBans: [String: CommunityBan] = [:]
    let now: @Sendable () -> Date

    var statusMessage: UiMessage?
    var summary = CommunityWorkspaceSummary()
    var modlogReinstate = CommunityModlogReinstateState()
    var approvalQueue = CommunityApprovalQueueState()
    var rowPagination = CursorPaginationState<CommunityForwardRow>()
    var postEmbedsByPostId: [String: UrlEmbed] = [:]
    var rssFeedItemEmbedsById: [String: UrlEmbed] = [:]
    var automodPagination = CursorPaginationState<CommunityForwardRow>()
    var pendingReportPagination = CursorPaginationState<CommunityPendingReport>()
    var modmailThreadPagination = CursorPaginationState<CommunityModmailThread>()
    var modmailEndCursor: String?
    var isLoadingMoreModmail = false
    var modmailPaginationError: UiMessage?
    var modmailThreadHeader: CommunityModmailHeader?
    @ObservationIgnored
    var modmailRowIds: Set<String> = []
    @ObservationIgnored
    var modmailLoadRevision = 0
    @ObservationIgnored
    var communityLoadRevision = 0
    @ObservationIgnored
    var moderationResultsRequestRevision = 0
    @ObservationIgnored
    var pendingPostReviewRevision = 0
    @ObservationIgnored
    var moderationTransparencyContinuationToken = 0
    @ObservationIgnored
    var modmailPageRequestRevision = 0
    var applicationQuestions: [CommunityApplicationQuestion] = []
    var communityDetail: CommunityResponse? {
        didSet { discardApplicationReviewDataIfUnauthorized() }
    }

    var listItemCounts: CommunityListItemCounts?
    var suppressCommunityDigestsWhileOnVacation = false
    var state: CommunitySurfaceState = .idle

    let agentPromptWorkspace: CommunityAgentPromptWorkspace
    let currentUserId: String?
    let replyAttempts = ReplyAttempts()
    let client: APIClient?
    let isAdministrator: Bool
    let isSiteModerator: Bool
    let isApplicationFormRoute: Bool
    let slug: String
    let modmailThreadId: String?

    init(
        client: APIClient?,
        slug: String,
        initialTab: CommunitySurfaceTab = .posts,
        currentUserId: String? = nil,
        isAdministrator: Bool = false,
        isSiteModerator: Bool = false,
        isApplicationFormRoute: Bool = false,
        modmailThreadId: String? = nil,
        now: @escaping @Sendable () -> Date = Date.init
    ) {
        self.now = now
        agentPromptWorkspace = CommunityAgentPromptWorkspace(client: client, slug: slug)
        self.currentUserId = currentUserId
        self.client = client
        self.slug = slug
        self.isAdministrator = isAdministrator
        self.isSiteModerator = isSiteModerator
        self.isApplicationFormRoute = isApplicationFormRoute
        self.modmailThreadId = modmailThreadId
        selectedTab = initialTab
    }
}

extension CommunityDetailViewModel {
    var hasDurableSiteModerationAccess: Bool {
        isSiteModerator
    }

    func beginModmailPagination() {
        isLoadingMoreModmail = true
        modmailPaginationError = nil
    }

    func finishModmailPagination() {
        isLoadingMoreModmail = false
    }

    func failModmailPagination() {
        modmailPaginationError = UiMessage(.nativeSwiftEmptyStateUnableToLoad)
    }

    func succeedModmailPagination() {
        modmailPaginationError = nil
    }
}
