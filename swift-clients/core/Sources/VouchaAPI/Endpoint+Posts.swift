import Foundation
import VouchaModels

public enum CreatePostJSONValue: Encodable, Sendable {
    case string(String)
    case number(Double)
    case integer(Int)
    case bool(Bool)
    case null
    case array([CreatePostJSONValue])
    case object([String: CreatePostJSONValue])

    public static func parse(jsonString: String) throws -> CreatePostJSONValue {
        let data = Data(jsonString.utf8)
        let object = try JSONSerialization.jsonObject(with: data)
        return try jsonValue(from: object)
    }

    public func encode(to encoder: any Encoder) throws {
        switch self {
        case let .string(value):
            var container = encoder.singleValueContainer()
            try container.encode(value)
        case let .number(value):
            var container = encoder.singleValueContainer()
            try container.encode(value)
        case let .integer(value):
            var container = encoder.singleValueContainer()
            try container.encode(value)
        case let .bool(value):
            var container = encoder.singleValueContainer()
            try container.encode(value)
        case .null:
            var container = encoder.singleValueContainer()
            try container.encodeNil()
        case let .array(value):
            var container = encoder.singleValueContainer()
            try container.encode(value)
        case let .object(value):
            var container = encoder.singleValueContainer()
            try container.encode(value)
        }
    }
}

extension Endpoint {
    static func createPostEndpoint(
        path: String,
        postType: PostType,
        title: String,
        markdown: String,
        slug: String? = nil,
        broadcast: BroadcastScope = .everyone,
        privacy: PostPrivacy = .public,
        isAnonymous: Bool = false,
        url: String? = nil,
        urlId: String? = nil,
        rootId: String? = nil,
        parentId: String? = nil,
        reviewTopicRatings: [CreatePostReviewTopicRatingInput]? = nil,
        reviewExperienceIds: [String]? = nil,
        categories: [PostCategoryInput]? = nil,
        images: [CreatePostImageInput]? = nil,
        experienceTemplateKey: ExperienceTemplateKey? = nil,
        structuredData: CreatePostJSONValue? = nil,
        declaredLanguage: String? = nil,
        turnstileToken: String? = nil,
        recaptchaToken: String? = nil,
        followUp: ExperienceFollowUp? = nil,
        idempotencyKey: String
    ) -> Endpoint {
        Endpoint(
            .POST,
            path: path,
            headers: ["Idempotency-Key": idempotencyKey],
            body: CreatePostBody(
                postType: postType,
                title: title,
                markdown: markdown,
                slug: slug,
                broadcast: broadcast,
                privacy: privacy,
                isAnonymous: isAnonymous,
                url: url,
                urlId: urlId,
                rootId: rootId,
                parentId: parentId,
                reviewTopicRatings: reviewTopicRatings,
                reviewExperienceIds: reviewExperienceIds,
                categories: categories,
                images: images,
                experienceTemplateKey: experienceTemplateKey,
                structuredData: structuredData,
                declaredLanguage: declaredLanguage,
                cfTurnstileResponse: turnstileToken,
                recaptchaToken: recaptchaToken,
                followUpToPostId: followUp?.postId,
                subjectIndividualId: followUp?.subjectIndividualId
            )
        )
    }
}

public extension Endpoint {
    static func createPost(
        postType: PostType,
        title: String,
        markdown: String,
        slug: String? = nil,
        broadcast: BroadcastScope = .everyone,
        privacy: PostPrivacy = .public,
        isAnonymous: Bool = false,
        url: String? = nil,
        urlId: String? = nil,
        rootId: String? = nil,
        parentId: String? = nil,
        reviewTopicRatings: [CreatePostReviewTopicRatingInput]? = nil,
        reviewExperienceIds: [String]? = nil,
        categories: [PostCategoryInput]? = nil,
        images: [CreatePostImageInput]? = nil,
        experienceTemplateKey: ExperienceTemplateKey? = nil,
        structuredData: CreatePostJSONValue? = nil,
        declaredLanguage: String? = nil,
        turnstileToken: String? = nil,
        recaptchaToken: String? = nil,
        followUp: ExperienceFollowUp? = nil,
        idempotencyKey: String
    ) -> Endpoint {
        createPostEndpoint(
            path: "/api/v1/posts",
            postType: postType,
            title: title,
            markdown: markdown,
            slug: slug,
            broadcast: broadcast,
            privacy: privacy,
            isAnonymous: isAnonymous,
            url: url,
            urlId: urlId,
            rootId: rootId,
            parentId: parentId,
            reviewTopicRatings: reviewTopicRatings,
            reviewExperienceIds: reviewExperienceIds,
            categories: categories,
            images: images,
            experienceTemplateKey: experienceTemplateKey,
            structuredData: structuredData,
            declaredLanguage: declaredLanguage,
            turnstileToken: turnstileToken,
            recaptchaToken: recaptchaToken,
            followUp: followUp,
            idempotencyKey: idempotencyKey
        )
    }

}
