import VouchaModels

public extension Endpoint {
    static func createCommunityPost(
        communityIdOrSlug: String,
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
        subjectIndividualId: String? = nil,
        declaredLanguage: String? = nil,
        turnstileToken: String? = nil,
        recaptchaToken: String? = nil,
        idempotencyKey: String
    ) -> Endpoint {
        createPostEndpoint(
            path: "/api/v1/communities/\(Endpoint.pathSegment(communityIdOrSlug))/posts",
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
            subjectIndividualId: subjectIndividualId,
            declaredLanguage: declaredLanguage,
            turnstileToken: turnstileToken,
            recaptchaToken: recaptchaToken,
            idempotencyKey: idempotencyKey
        )
    }
}
