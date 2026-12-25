@testable import VouchaAPI
import VouchaModels

/// The fixture carries whole post rows and their facts; this DTO reads neither set of paths.
private let unreadExperiencePostPaths: [String] = (1_111 ... 1_114).flatMap { suffix in
    let id = "70000000-0000-7000-8000-00000000\(suffix)"
    let facts = ["occurred_on", "occurred_precision", "outcome", "outcome_text"]
        .map { "post_experience_facts.\(id).\($0)" }
    let row = [
        "created_by.display_account", "declared_language", "experience_template_key",
        "is_flagged_by_openai_omni_moderation", "lingua_rs_detected_language", "post_related_topics",
        "proof_verified", "review_topic_ratings", "structured_data.currency", "structured_data.topic_ids",
        "topic_recommendation", "updated_by", "url_id"
    ]
    let editor = [
        "__entity_type", "account_type", "display_account", "id", "profile_image_id",
        "profile_image_placement", "profile_image_placement.image_id",
        "profile_image_placement.placement_id", "profile_image_placement.placement_revision", "roles",
        "use_display_name_from", "username"
    ].map { "updated_by.\($0)" }
    return facts + ["post_experience_facts.\(id)"] + (row + editor).map { "posts.\(id).\($0)" }
}

let topicExperienceApiFixtureCoverage: [RegisteredFixture] = [
    // The page reads `post_experience_facts`; `TopicExperiencesTests` checks each of them.
    RegisteredFixture(id: "native.topics.experiences.list") {
        try assertFixtureCoversDTO(
            $0,
            as: UserProfilePostFeedResponse.self,
            ignoring: Set(unreadExperiencePostPaths)
                .union(["communities", "post_experience_facts", "results.__entity_type"])
        )
    },
    RegisteredFixture(id: "native.topics.experiences.summary") {
        try assertFixtureCoversDTO($0, as: TopicExperienceSummaryResponse.self)
    }
]

/// The list request is built by the query the topic page uses.
let topicExperienceFixtureEndpoints: [String: Endpoint] = [
    "native.topics.experiences.list": Endpoint(
        .GET,
        path: "/api/v1/posts",
        queryItems: NativePostBrowseQuery(
            sort: "new", timeRange: "all", topic: .experienceTopic("fixture-rewards-card"),
            hasHackerNewsReferences: false, postTypes: "experience", limit: 25
        ).queryItems(after: nil)
    ),
    "native.topics.experiences.summary": .topicExperienceSummary(idOrSlug: "fixture-rewards-card")
]
