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
    public var categoryDrafts: [NativePostComposeCategoryDraft] = []
    /// Nil writes a free-form experience.
    public var experienceTemplateKey: ExperienceTemplateKey? {
        didSet { discardExperienceFieldError() }
    }

    public var experienceStructuredDataJSON = "" {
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
    var imageLimit: Int?
    var imageLimitGeneration = 0
    @ObservationIgnored
    var imageUploadTask: Task<Void, Never>?
    public internal(set) var drafts: [NativeRouteDestinationRow] = []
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
        followUp: ExperienceFollowUp? = nil
    ) {
        self.client = client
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
        if let followUp {
            postType = .experience
            experienceTemplateKey = followUp.templateKey
        }
        self.appAttestationService = appAttestationService ?? AppAttestationService.makeDefault(client: client)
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
            hasCoreText && parseStructuredData() != nil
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

    public func addReviewTopicRating() {
        reviewTopicRatings.append(.init())
    }

    public func removeReviewTopicRating(at index: Int) {
        guard reviewTopicRatings.indices.contains(index) else { return }
        reviewTopicRatings.remove(at: index)
        if reviewTopicRatings.isEmpty {
            reviewTopicRatings = [.init()]
        }
    }

    public func saveDraft() {
        guard hasDraftContent else { return }
        guard !isUploadingImages else {
            imageUploadErrorMessage = .app(UiMessage(.nativeSwiftPostComposeImageWaitForDraft))
            return
        }
        drafts.insert(draftRow, at: 0)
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

        let canonicalIntent = contributionCanonicalIntent
        let idempotencyKey = await contributionIdentity.key(surface: "post", canonicalIntent: canonicalIntent)

        if let endpoint = await attestedCreateEndpoint(idempotencyKey: idempotencyKey) {
            await submit(
                client: client,
                endpoint: endpoint,
                fallbackToTurnstile: true,
                canonicalIntent: canonicalIntent
            )
            return
        }

        guard let turnstileToken else {
            drafts.insert(draftRow, at: 0)
            state = .required(.turnstile)
            return
        }

        await submit(
            client: client,
            endpoint: makeCreateEndpoint(turnstileToken: turnstileToken, idempotencyKey: idempotencyKey),
            fallbackToTurnstile: false,
            canonicalIntent: canonicalIntent
        )
    }
}
