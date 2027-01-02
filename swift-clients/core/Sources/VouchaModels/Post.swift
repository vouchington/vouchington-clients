import Foundation

public struct Post: Codable, Identifiable, Sendable {
    public let entityType: String?
    public let id: String
    public let slug: String?
    public let placeholderState: String?
    public var reviewTopicRatings: [ReviewRating]?
    public var commentFoldReason: String?
    public let postType: PostType
    public var experienceReferralTopics: [ExperienceReferralTopic]?
    public var experienceTemplateKey: String?
    public var structuredData: ExperienceDetails?
    public var experienceSeriesPreview: [ExperienceSeriesMember]?
    public var experienceSeriesNeighbors: ExperienceSeriesNeighbors?
    public var canAddExperienceFollowUp: Bool?
    public var canFollowExperienceSeries: Bool?
    public let title: String?
    public let declaredLanguage: String?
    public let linguaRsDetectedLanguage: String?
    public let markdown: String?
    public let html: String?
    @TolerantNullable
    public var parentId: String?
    @RequiredNullable public var rootId: String?
    public var rootPostType: PostType?
    /// Nullable: `maskAnonymousPost` sets this to `null` for other users' anonymous posts.
    public let createdById: String?
    public let createdAt: Date
    public let provenance: PublicContentProvenance?
    public let staffProvenance: StaffContentProvenance?
    public let broadcast: BroadcastScope?
    public let privacy: PostPrivacy
    public var proofVerified: Bool?
    public let isAnonymous: Bool
    @RequiredNullable
    public var communityId: String?
    public let clearanceStatus: ClearanceStatus?
    @TolerantNullable
    public var approvedAt: Date?
    @TolerantNullable
    public var inReviewAt: Date?
    @TolerantNullable
    public var rejectedAt: Date?
    public let metrics: PostMetrics?
    public let election: PostElection?
    public let createdBy: PublicUser?
    public let updatedAt: Date?
    @RequiredNullable
    public var deletedAt: Date?
    @RequiredNullable
    public var deletedById: String?
    @RequiredNullable
    public var lockedAt: Date?
    @RequiredNullable
    public var lockedById: String?
    public let canEditContent: Bool?
    public let canDelete: Bool?
    public var removedFromCommunity: Bool?
    public let canLock: Bool?
    public let aiSummaryMarkdown: String?
    @RequiredNullable
    public var archivedAt: Date?
    @RequiredNullable
    public var archivedById: String?
    @RequiredNullable
    public var clearanceReason: String?
    @RequiredNullable
    public var clearanceUpdatedAt: Date?
    @TolerantNullable
    public var spamDetectionCreatedAt: Date?
    @TolerantNullable
    public var spamDetectionFlagged: Bool?
    @TolerantNullable
    public var spamDetectionResults: DecodedJSONValue?
    @TolerantNullable
    public var spamDetectionScore: Double?
    @RequiredNullable
    public var updatedById: String?
    public let postExplicitCategories: [PostExplicitCategory]?
    public let postHashtags: [PostHashtag]?
    public let images: [PostImagePlacement]?
    private enum TransportCodingKeys: String, CodingKey {
        case entityType = "__entityType"
        case experienceTemplateKey, structuredData, experienceReferralTopics, commentFoldReason, reviewTopicRatings
        case experienceSeriesPreview, experienceSeriesNeighbors, canAddExperienceFollowUp, canFollowExperienceSeries
        case id, slug, placeholderState, postType, title, declaredLanguage, linguaRsDetectedLanguage, markdown, html
        case parentId = "parentPostId", rootId = "rootPostId", rootPostType
        case createdById, createdAt, broadcast, privacy, isAnonymous, communityId, provenance, staffProvenance
        case proofVerified, clearanceStatus, approvedAt, inReviewAt, rejectedAt
        case metrics, election, createdBy, updatedAt, deletedAt, deletedById, lockedAt, lockedById
        case canEditContent, canDelete, removedFromCommunity, canLock, aiSummaryMarkdown, archivedAt, archivedById
        case clearanceReason, clearanceUpdatedAt, spamDetectionCreatedAt, spamDetectionFlagged
        case spamDetectionResults, spamDetectionScore, updatedById, postExplicitCategories, postHashtags, images
    }
}

extension Post {
    public init(
        id: String,
        slug: String?,
        postType: PostType,
        title: String?,
        declaredLanguage: String? = nil,
        linguaRsDetectedLanguage: String? = nil,
        markdown: String?,
        html: String?,
        parentId: String?,
        rootId: String?,
        createdById: String?,
        createdAt: Date,
        provenance: PublicContentProvenance? = nil,
        staffProvenance: StaffContentProvenance? = nil,
        broadcast: BroadcastScope?,
        privacy: PostPrivacy,
        proofVerified: Bool? = nil,
        isAnonymous: Bool,
        communityId: String?,
        clearanceStatus: ClearanceStatus?,
        metrics: PostMetrics? = nil,
        election: PostElection? = nil,
        createdBy: PublicUser? = nil,
        updatedAt: Date? = nil,
        deletedAt: Date? = nil,
        deletedById: String? = nil,
        lockedAt: Date? = nil,
        lockedById: String? = nil,
        canEditContent: Bool? = nil,
        canDelete: Bool? = nil,
        canLock: Bool? = nil,
        postExplicitCategories: [PostExplicitCategory]? = nil,
        postHashtags: [PostHashtag]? = nil,
        placeholderState: String? = nil,
        images: [PostImagePlacement]? = nil
    ) {
        entityType = nil
        self.id = id
        self.slug = slug
        self.postType = postType
        self.title = title
        self.declaredLanguage = declaredLanguage
        self.linguaRsDetectedLanguage = linguaRsDetectedLanguage
        self.markdown = markdown
        self.html = html
        self.parentId = parentId
        self.rootId = rootId
        self.createdById = createdById
        self.createdAt = createdAt
        self.provenance = provenance
        self.staffProvenance = staffProvenance
        self.broadcast = broadcast
        self.privacy = privacy
        self.proofVerified = proofVerified
        self.isAnonymous = isAnonymous
        self.communityId = communityId
        self.clearanceStatus = clearanceStatus
        approvedAt = nil
        inReviewAt = nil
        rejectedAt = nil
        self.metrics = metrics
        self.election = election
        self.createdBy = createdBy
        self.updatedAt = updatedAt
        self.deletedAt = deletedAt
        self.deletedById = deletedById
        self.lockedAt = lockedAt
        self.lockedById = lockedById
        self.canEditContent = canEditContent
        self.canDelete = canDelete
        self.canLock = canLock
        aiSummaryMarkdown = nil
        archivedAt = nil
        archivedById = nil
        clearanceReason = nil
        clearanceUpdatedAt = nil
        spamDetectionCreatedAt = nil
        spamDetectionFlagged = nil
        spamDetectionResults = nil
        spamDetectionScore = nil
        updatedById = nil
        self.postExplicitCategories = postExplicitCategories
        self.postHashtags = postHashtags
        self.placeholderState = placeholderState
        self.images = images
    }

    private enum CodingKeys: String, CodingKey {
        case entityType = "__entityType"
        case experienceTemplateKey, structuredData, experienceReferralTopics, commentFoldReason, reviewTopicRatings
        case experienceSeriesPreview, experienceSeriesNeighbors, canAddExperienceFollowUp, canFollowExperienceSeries
        case id, slug, placeholderState, postType, title, declaredLanguage, linguaRsDetectedLanguage, markdown, html
        case parentId = "parentPostId", rootId = "rootPostId", rootPostType
        case createdById, createdAt, broadcast, privacy, isAnonymous, communityId, provenance, staffProvenance
        case proofVerified, clearanceStatus, approvedAt, inReviewAt, rejectedAt
        case metrics, election, createdBy, updatedAt, deletedAt, deletedById, lockedAt, lockedById
        case canEditContent, canDelete, removedFromCommunity, canLock, aiSummaryMarkdown, archivedAt, archivedById
        case clearanceReason, clearanceUpdatedAt, spamDetectionCreatedAt, spamDetectionFlagged
        case spamDetectionResults, spamDetectionScore, updatedById, postExplicitCategories, postHashtags, images
    }
}
