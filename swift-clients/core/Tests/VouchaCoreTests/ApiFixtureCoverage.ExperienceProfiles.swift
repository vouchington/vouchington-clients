import VouchaAPI
import VouchaModels

private struct PostingLimitFixture: Codable {
    let code: String
    let message: String
    let retryAfterSeconds: Int
    let canUpgrade: Bool?
}

let experienceProfileFixtureCoverage: [RegisteredFixture] = [
    RegisteredFixture(id: "native.posts.create.cooldown") {
        try assertFixtureCoversDTO($0, as: PostingLimitFixture.self)
    },
    RegisteredFixture(id: "native.posts.create.quota") {
        try assertFixtureCoversDTO($0, as: PostingLimitFixture.self)
    },
    RegisteredFixture(id: "native.my.experience-subjects") {
        try assertFixtureCoversDTO($0, as: Page<ExperienceSubjectOption>.self)
    },
    RegisteredFixture(id: "native.my.financial-profile.self") {
        try assertFixtureCoversDTO($0, as: ExperienceProfileResponse.self)
    },
    RegisteredFixture(id: "native.my.financial-profile.member") {
        try assertFixtureCoversDTO($0, as: ExperienceProfileResponse.self)
    },
    RegisteredFixture(id: "native.my.financial-profile.update") {
        try assertFixtureCoversDTO($0, as: ExperienceProfileResponse.self)
    },
    RegisteredFixture(id: "native.my.experience-profile-records.save") {
        try assertFixtureCoversDTO($0, as: [String: String].self)
    },
    RegisteredFixture(id: "native.posts.experience.create") {
        // The create response uses the same display projection as topic experiences, with a null slug.
        try assertFixtureCoversDTO($0, as: PostEnvelope.self, ignoring: [
            "post.slug", "post.structured_data.currency", "post.structured_data.topic_ids"
        ])
    },
    RegisteredFixture(id: "native.topics.search.experience") {
        try assertFixtureCoversDTO($0, as: TopicSearchResponse.self)
    }
]

private let memberId = "70000000-0000-7000-8000-000000005611"
private let postId = "70000000-0000-7000-8000-000000005613"

private let limitedPost = Endpoint.createPost(
    postType: .discussion, title: "Travel plans", markdown: "Where should we go? #travel",
    broadcast: nil, privacy: nil, idempotencyKey: "70000000-0000-7000-8000-000000005641"
)

let experienceProfileFixtureEndpoints: [String: Endpoint] = [
    "native.posts.create.cooldown": limitedPost,
    "native.posts.create.quota": limitedPost,
    "native.my.experience-subjects": .experienceSubjects(),
    "native.my.financial-profile.self": .experienceProfile(subjectId: nil),
    "native.my.financial-profile.member": .experienceProfile(subjectId: memberId),
    "native.my.financial-profile.update": .updateExperienceProfile(
        postId: postId, changes: ["credit_score_range": .string("740-799")]
    ),
    "native.my.experience-profile-records.save": .saveApprovedExperience(postId: postId),
    "native.topics.search.experience": .topics(query: "card", limit: nil),
    "native.posts.experience.create": .createPost(
        postType: .experience, title: "Card application", markdown: "The application was approved.",
        broadcast: nil, privacy: nil, experienceTemplateKey: .creditCard,
        structuredData: .object([
            "topic_ids": .array([.string("70000000-0000-7000-8000-000000005614")]),
            "attempt": .string("apply"),
            "result": .string("approved"),
            "application_date": .string("2026-11-12"),
            "currency": .string("usd"),
            "credit_score_range": .string("740-799")
        ]),
        subjectIndividualId: memberId, idempotencyKey: "70000000-0000-7000-8000-000000005615"
    )
]
