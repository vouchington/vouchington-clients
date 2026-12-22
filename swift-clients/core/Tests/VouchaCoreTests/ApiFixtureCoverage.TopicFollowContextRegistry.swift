import VouchaModels

/// Keys the fixtures send as null, which the synthesized encoder omits.
private let nullFields: Set<String> = [
    "following_topic_followers.next_cursor",
    "following_topic_followers.users.profile_image_id",
    "positive_by_following.users.profile_image_id"
]

let topicFollowContextApiFixtureCoverage: [RegisteredFixture] = [
    "native.topics.follow-context.exact-page",
    "native.topics.follow-context.lower-bound-page",
    "native.topics.follow-context.continuation-page"
].map { id in
    RegisteredFixture(id: id) {
        try assertFixtureCoversDTO($0, as: TopicFollowContextResponse.self, ignoring: nullFields)
    }
}
