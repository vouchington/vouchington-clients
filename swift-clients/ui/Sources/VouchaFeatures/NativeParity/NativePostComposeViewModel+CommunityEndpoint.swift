import Foundation
import VouchaAPI

extension NativePostComposeViewModel {
    func makeCommunityCreateEndpoint(
        communityIdOrSlug: String,
        turnstileToken: String?,
        idempotencyKey: String
    ) -> Endpoint {
        switch postType {
        case .link:
            Endpoint.createCommunityPost(
                communityIdOrSlug: communityIdOrSlug,
                postType: postType,
                title: title,
                markdown: bodyText,
                url: linkURL.trimmedOrNil,
                categories: postCategoryInputs,
                images: imageInputs.isEmpty ? nil : imageInputs,
                turnstileToken: turnstileToken,
                idempotencyKey: idempotencyKey
            )
        case .review:
            makeCommunityReviewEndpoint(
                communityIdOrSlug: communityIdOrSlug,
                turnstileToken: turnstileToken,
                idempotencyKey: idempotencyKey
            )
        case .experience:
            Endpoint.createCommunityPost(
                communityIdOrSlug: communityIdOrSlug,
                postType: postType,
                title: title,
                markdown: bodyText,
                categories: postCategoryInputs,
                images: imageInputs.isEmpty ? nil : imageInputs,
                experienceTemplateKey: experienceTemplateKey,
                structuredData: parseStructuredData(),
                subjectIndividualId: profileState.selectedId,
                turnstileToken: turnstileToken,
                idempotencyKey: idempotencyKey
            )
        default:
            Endpoint.createCommunityPost(
                communityIdOrSlug: communityIdOrSlug,
                postType: postType,
                title: title,
                markdown: bodyText,
                categories: postCategoryInputs,
                images: imageInputs.isEmpty ? nil : imageInputs,
                turnstileToken: turnstileToken,
                idempotencyKey: idempotencyKey
            )
        }
    }

    private func makeCommunityReviewEndpoint(
        communityIdOrSlug: String,
        turnstileToken: String?,
        idempotencyKey: String
    ) -> Endpoint {
        Endpoint.createCommunityPost(
            communityIdOrSlug: communityIdOrSlug,
            postType: postType,
            title: title,
            markdown: bodyText,
            reviewTopicRatings: reviewTopicRatings.filter(\.isValid).map {
                .init(topicId: $0.topicId.trimmingCharacters(in: .whitespacesAndNewlines), rating: $0.rating)
            },
            reviewExperienceIds: reviewExperiences.submittedIds,
            categories: postCategoryInputs,
            images: imageInputs.isEmpty ? nil : imageInputs,
            turnstileToken: turnstileToken,
            idempotencyKey: idempotencyKey
        )
    }
}
