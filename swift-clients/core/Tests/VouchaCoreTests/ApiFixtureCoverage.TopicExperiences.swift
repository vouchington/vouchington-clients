@testable import VouchaAPI
import VouchaModels

let topicExperienceApiFixtureCoverage: [RegisteredFixture] = [
    // The page reads `post_experience_facts`; `TopicExperiencesTests` checks each of them.
    RegisteredFixture(id: "native.topics.experiences.list") {
        try assertFixtureCoversDTO(
            $0,
            as: UserProfilePostFeedResponse.self,
            ignoring: ["communities", "post_experience_facts", "results.__entity_type"]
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
