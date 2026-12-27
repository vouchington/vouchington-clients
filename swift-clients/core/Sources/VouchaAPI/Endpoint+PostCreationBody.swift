import VouchaModels

public struct CreatePostImageInput: Encodable, Sendable {
    public let imageId: String
    public let orderIndex: Int
    public let caption: String?

    public init(imageId: String, orderIndex: Int, caption: String? = nil) {
        self.imageId = imageId
        self.orderIndex = orderIndex
        self.caption = caption
    }
}

public struct CreatePostReviewTopicRatingInput: Encodable, Sendable {
    public let topicId: String
    public let rating: Int

    public init(topicId: String, rating: Int) {
        self.topicId = topicId
        self.rating = rating
    }
}

struct CreatePostBody: Encodable {
    let postType: PostType
    let title: String
    let markdown: String
    let slug: String?
    let broadcast: BroadcastScope?
    let privacy: PostPrivacy?
    let isAnonymous: Bool
    let url: String?
    let urlId: String?
    let rootId: String?
    let parentId: String?
    let reviewTopicRatings: [CreatePostReviewTopicRatingInput]?
    let reviewExperienceIds: [String]?
    let categories: [PostCategoryInput]?
    let images: [CreatePostImageInput]?
    let experienceTemplateKey: ExperienceTemplateKey?
    let structuredData: CreatePostJSONValue?
    let declaredLanguage: String?
    let cfTurnstileResponse: String?
    let recaptchaToken: String?
    let followUpToPostId: String?
    let subjectIndividualId: String?
}
