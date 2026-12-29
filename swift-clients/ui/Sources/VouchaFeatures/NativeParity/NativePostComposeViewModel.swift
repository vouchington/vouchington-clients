import Foundation
import Observation
import VouchaAPI
import VouchaAuth
import VouchaCore
import VouchaLocalization
import VouchaModels

public enum NativePostComposeRequirement: Sendable {
    case turnstile
}

public enum NativePostComposeState: Sendable {
    case idle
    case loading
    case loaded
    case required(NativePostComposeRequirement)
    case error(VouchaError)
}

@Observable
@MainActor
public final class NativePostComposeViewModel {
    public var title = ""
    public var bodyText = ""
    public var linkURL = ""
    public var postType: PostType = .discussion
    public var reviewTopicRatings: [NativePostComposeReviewTopicRatingDraft] = [
        .init()
    ]
    let reviewExperiences: ReviewExperiencePickerModel
    public var categoryDrafts: [NativePostComposeCategoryDraft] = []
    /// Nil writes a free-form experience.
    public var experienceTemplateKey: ExperienceTemplateKey? {
        didSet {
            if oldValue != experienceTemplateKey, followUp == nil {
                experience.switchFormat(to: experienceTemplateKey, profile: profileState.profile)
            }
            discardExperienceFieldError()
        }
    }

    let composeEpoch: UInt64?
    let hasExperienceAccount: Bool
    var profileState = ExperienceProfileState()
    var topicSearch = ExperienceTopicSearch()
    var profileFailures: [UiMessageKey] = []
    var experience = ExperienceDraft() {
        didSet { discardExperienceFieldError() }
    }

    /// What the server refused in the structured data, until the form changes.
    public internal(set) var experienceFieldError: UiMessageKey?
    /// A refusal that arrives after an edit describes a form the member no longer has.
    var experienceFormChangedSincePublish = false
    public var turnstileToken: String?
    var images: [NativePostComposeImageDraft] = []
    var isUploadingImages = false
    var pendingImagePreviews: [NativePostComposePendingImagePreview] = []
    var imageUploadErrorMessage: UiVerbatimText?
    var activeImageUploadBatches = 0
    var imageUploadGeneration = 0
    var markdownLimit: Int?
    var imageLimit: Int?
    var imageLimitGeneration = 0
    @ObservationIgnored
    var imageUploadTask: Task<Void, Never>?
    var savedDrafts: [NativePostDraft] = []
    public internal(set) var publishedPostId: String?
    public internal(set) var state: NativePostComposeState = .idle
    let emailVerificationGate = EmailVerificationGatedMutation()

    let client: APIClient?
    let imageUploadService: ImageUploadService?
    let communityIdOrSlug: String?
    /// Set for a follow-up: the form stays an experience and every request carries the series link.
    let followUp: ExperienceFollowUp?
    let isAdministrator: Bool
    let appAttestationService: AppAttestationService?
    let contributionIdentity = ContributionRequestIdentity()
    let logger = VouchaLogger(category: "NativePostComposeViewModel")

    public init(
        client: APIClient?,
        communityIdOrSlug: String? = nil,
        initialPostType: PostType = .discussion,
        isAdministrator: Bool = false,
        imageUploadProtocolClasses: [AnyClass]? = nil,
        appAttestationService: AppAttestationService? = nil,
        followUp: ExperienceFollowUp? = nil,
        currentUserId: String? = nil
    ) {
        self.client = client
        composeEpoch = client?.sessionEpoch
        hasExperienceAccount = currentUserId != nil
        reviewExperiences = ReviewExperiencePickerModel(client: client, userId: currentUserId)
        imageUploadService = client.map {
            ImageUploadService(client: $0, uploadProtocolClasses: imageUploadProtocolClasses)
        }
        self.communityIdOrSlug = communityIdOrSlug
        self.isAdministrator = isAdministrator
        postType = Self.normalizedPostType(
            initialPostType,
            communityIdOrSlug: communityIdOrSlug,
            isAdministrator: isAdministrator
        )
        self.followUp = followUp
        self.appAttestationService = appAttestationService ?? AppAttestationService.makeDefault(client: client)
        if let followUp {
            postType = .experience
            experienceTemplateKey = followUp.templateKey
            profileState.selectedId = followUp.subjectIndividualId
        }
    }

    public var canSubmit: Bool {
        if isUploadingImages {
            return false
        }
        guard availablePostTypes.contains(postType) else { return false }
        guard postType != .discussion || hasValidDiscussionCategoryDrafts else { return false }
        return switch postType {
        case .link:
            !linkURL.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
        case .review:
            hasCoreText && hasValidReviewRatings
        case .experience:
            hasCoreText && !profileState.loading && client?.sessionEpoch == composeEpoch && parseStructuredData() != nil
        case .story:
            false
        default:
            hasCoreText
        }
    }

    public var canSaveDraft: Bool {
        hasDraftContent && !isUploadingImages
    }

    public var isLoading: Bool {
        if case .loading = state {
            return true
        }
        return false
    }

    /// Whether `publish()` can proceed without first requiring a manual Turnstile challenge —
    /// true once a Turnstile token has been captured, or whenever App Attest is available as a
    /// hardware-backed substitute for it.
    public var canPublish: Bool {
        canSubmit && !isLoading && (turnstileToken != nil || appAttestationService?.isSupported == true)
    }

    public func saveDraft() {
        guard hasDraftContent else { return }
        guard !isUploadingImages else {
            imageUploadErrorMessage = .app(UiMessage(.nativeSwiftPostComposeImageWaitForDraft))
            return
        }
        recordDraft()
        resetFormAfterSave()
        state = .loaded
    }

    public func publish() async {
        guard !isLoading else { return }
        guard hasDraftContent, canSubmit else { return }
        state = .loading
        experienceFieldError = nil
        experienceFormChangedSincePublish = false
        guard let client else {
            saveDraft()
            return
        }

        // Freeze both proof variants before key allocation or attestation can suspend.
        profileFailures = []
        let profileUpdate = profileWrite
        let request = unkeyedEndpoint(turnstileToken: nil)
        let fallback = turnstileToken.map { unkeyedEndpoint(turnstileToken: $0) }
        let intent = canonicalIntent(for: request)
        let key = await contributionIdentity.key(surface: "post", canonicalIntent: intent)
        let headers = ["Idempotency-Key": key]
        let attested = await attestedCreateEndpoint(request.withHeaders(headers))
        await submit(
            client: client,
            attested: attested,
            turnstile: fallback?.withHeaders(headers),
            canonicalIntent: intent,
            profileUpdate: profileUpdate
        )
    }
}
