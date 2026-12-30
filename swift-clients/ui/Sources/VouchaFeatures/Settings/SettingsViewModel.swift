import Foundation
import Observation
import VouchaAPI
import VouchaAuth
import VouchaCore
import VouchaLocalization
import VouchaModels

@Observable
@MainActor
public final class SettingsViewModel {
    public internal(set) var state: LoadState = .idle
    public internal(set) var identity: PrivateUser?
    public internal(set) var profileLinks: [VouchaModels.ProfileLink] = []
    var apiKeyPagination = CursorPaginationState<ApiKey>()
    var oauthGrantPagination = CursorPaginationState<OAuthGrant>()
    public internal(set) var apiKeyScopeSelection = ApiKeyScopeSelection()
    public internal(set) var credentialState: LoadState = .idle
    public internal(set) var oauthGrantState: LoadState = .idle
    public internal(set) var apiKeyCreationInFlight = false
    public internal(set) var apiKeySecretOperationInFlight = false
    public internal(set) var apiKeyRotationInFlight: Set<String> = []
    @ObservationIgnored
    var apiKeyRotationOwnerState = ApiKeyRotationOwnerState()
    @ObservationIgnored var activeMainSettingsLoadGeneration: Int?
    var federationSave: FederationSave?
    @ObservationIgnored
    var createdApiKeysDuringMainLoad: [ApiKey] = []
    @ObservationIgnored var credentialLoadGeneration = 0
    var identityResume = IdentityResumeState()
    @ObservationIgnored
    var oauthGrantLoadGeneration = 0
    @ObservationIgnored
    var revokedOAuthGrantIds: Set<String> = []
    var pushSubscriptionPagination = CursorPaginationState<WebPushSubscription>()
    var sessionPagination = CursorPaginationState<AuthSession>()
    @ObservationIgnored var settingsLoadGeneration = 0
    @ObservationIgnored
    var revokedApiKeyIds: Set<String> = []
    @ObservationIgnored
    var revokedPushSubscriptionIds: Set<String> = []
    @ObservationIgnored
    var revokedSessionIds: Set<String> = []
    @ObservationIgnored var revokedAllSessions = false
    public internal(set) var membership: NativeMembershipEntitlement?
    public internal(set) var membershipOverview: NativeMembershipOverview?
    public internal(set) var membershipSnapshotIsStale = false
    public internal(set) var membershipPlans: [String: [MembershipSkuSummary]] = [:]
    public internal(set) var membershipBenefitCatalog: MembershipBenefitCatalog?
    public internal(set) var dataRequest: UserDataRequest?
    public internal(set) var latestRawAPIKey: String?
    public internal(set) var apiKeyLifetimeDays: Int? = 90
    public internal(set) var membershipCheckoutURL: String?
    public internal(set) var membershipPortalURL: String?
    public internal(set) var statusMessage: UiVerbatimText?
    public internal(set) var localLLMStatusMessage: UiVerbatimText?
    public internal(set) var blueskyLinkState: NativeBlueskyLinkState = .idle
    public internal(set) var oauthProviderInFlight: NativeOAuthProvider?
    public internal(set) var oauthErrorMessage: UiVerbatimText?
    public internal(set) var blueskyLinkExpiresAt: Date?
    var savedUiLocale: String?

    public var username = ""
    public var displayNameSource: DisplayNameSource = .username
    public var profileImageId = ""
    public var profileMarkdown = ""
    public var followsVisibility: UserPrivacyAudience = .everyone
    public var topicFollowsVisibility: UserPrivacyAudience = .everyone
    public var rssFeedFollowsVisibility: UserPrivacyAudience = .everyone
    public var communityMembershipsVisibility: UserPrivacyAudience = .everyone
    public var followersVisibility: UserPrivacyAudience = .everyone
    public var likesVisibility: UserPrivacyAudience = .everyone
    public var cardsVisibility: UserPrivacyAudience = .everyone
    public var rewardsProgramStatusesVisibility: UserPrivacyAudience = .everyone
    public var spendingCategoriesVisibility: UserPrivacyAudience = .nobody
    public var directMessagesAudience: UserPrivacyAudience = .everyone
    public var uiLocale = SettingsViewModel.siteDefaultUiLocale
    public var defaultPostBroadcast = "everyone"
    public var defaultPostPrivacy = "public"
    public var processingRestrictedAt = false
    public var thirdPartyMarketing = false
    public var blueskyHandle = ""

    public var profileLinkType: ProfileLinkType = .url
    public var profileLinkURL = ""
    public var profileLinkHandle = ""
    public var profileLinkName = ""
    public var profileLinkImageId = ""

    public var apiKeyLabel = ""
    public var apiKeyType: ApiKeyType = .rss {
        didSet { apiKeyScopeSelection.configure(type: apiKeyType) }
    }

    public var deleteConfirmation = ""
    public internal(set) var accountDeletionInFlight = false
    public var localLLMEnabled = false
    public internal(set) var localLLMConfiguration: LocalLLMConfiguration = .disabled
    public var localLLMDisplayName = ""
    public var localLLMEndpoint = ""
    public var localLLMModelsText = ""
    public var localLLMSelectedModel = ""
    public var localLLMAPIKey = ""
    public internal(set) var localLLMDraftEndpointID = UUID()

    let client: APIClient?
    var signInFactors: SignInFactorSettings?
    let freshConfirmation: FreshAccountConfirmationViewModel?
    let onLogoutRequired: @MainActor () -> Void
    let localLLMSettingsStore: LocalLLMSettingsStore
    let localLLMFeaturePolicy: LocalLLMFeaturePolicy
    let localLLMResponsesClient: OpenAICompatibleResponsesClient
    let blueskyLinkStore: NativeBlueskyLinkStore
    let nativeOAuthAuthorizationCoordinator: NativeOAuthAuthorizationCoordinator?
    let now: @Sendable () -> Date
    @ObservationIgnored
    private var blueskyResultObserver: NSObjectProtocol?
    /// Installed synchronously by the result observer so callers can wait for that exact reload.
    private nonisolated let blueskyResultTasks = BlueskyLinkResultTasks()
    var uiLocaleController: UiLocaleController?

    public init(
        client: APIClient?,
        uiLocaleController: UiLocaleController? = nil,
        onLogoutRequired: @escaping @MainActor () -> Void = {},
        nativeOAuthAuthorizationCoordinator: NativeOAuthAuthorizationCoordinator? = nil,
        freshGoogleAssertion: (any FreshProviderAssertion)? = nil,
        localLLMSettingsStore: LocalLLMSettingsStore = LocalLLMSettingsStore(),
        localLLMFeaturePolicy: LocalLLMFeaturePolicy = LocalLLMFeaturePolicy(),
        localLLMResponsesClient: OpenAICompatibleResponsesClient = OpenAICompatibleResponsesClient(),
        blueskyLinkStore: NativeBlueskyLinkStore = NativeBlueskyLinkStore(),
        now: @escaping @Sendable () -> Date = { Date() }
    ) {
        self.client = client
        freshConfirmation = client.map { FreshAccountConfirmationViewModel(
            client: $0,
            broker: nativeOAuthAuthorizationCoordinator,
            googleAssertion: freshGoogleAssertion
        ) }
        self.uiLocaleController = uiLocaleController
        self.onLogoutRequired = onLogoutRequired
        self.nativeOAuthAuthorizationCoordinator = nativeOAuthAuthorizationCoordinator
        self.localLLMSettingsStore = localLLMSettingsStore
        self.localLLMFeaturePolicy = localLLMFeaturePolicy
        self.localLLMResponsesClient = localLLMResponsesClient
        self.blueskyLinkStore = blueskyLinkStore
        self.now = now
        initializeBlueskyLinkState()
        blueskyResultObserver = NotificationCenter.default.addObserver(
            forName: .blueskyLinkResultDidChange,
            object: nil,
            queue: nil
        ) { [weak self] _ in
            let task = Task { @MainActor [weak self] in
                if let self {
                    await consumeBlueskyLinkResult()
                }
            }
            self?.blueskyResultTasks.set(task)
        }
    }

    deinit {
        if let blueskyResultObserver {
            NotificationCenter.default.removeObserver(blueskyResultObserver)
        }
    }
}

public enum NativeBlueskyLinkState: Equatable, Sendable {
    case idle
    case linking
    case awaitingCallback
    case finalizing
    case disconnecting
    case cancelled
    case expired
    case success
    case error(UiVerbatimText)
}

extension SettingsViewModel {
    func waitForBlueskyLinkResultConsumption() async {
        await blueskyResultTasks.wait()
    }

    func localized(_ key: UiMessageKey, parameters: [String: String] = [:]) -> String {
        if let uiLocaleController {
            return uiLocaleController.string(key, parameters: parameters)
        }
        return UiMessages.string(UiMessage(key, parameters: parameters), locale: .english)
    }

    func localized(_ text: UiVerbatimText) -> String {
        if let uiLocaleController {
            return uiLocaleController.string(text)
        }
        return UiMessages.string(text, locale: .english)
    }
}
