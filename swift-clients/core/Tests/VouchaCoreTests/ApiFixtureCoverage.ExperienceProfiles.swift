import VouchaAPI
import VouchaModels

let experienceProfileFixtureCoverage: [RegisteredFixture] = [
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
