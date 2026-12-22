@testable import VouchaAPI

let topicFollowContextFixtureEndpoints: [String: Endpoint] = [
    "native.topics.follow-context.exact-page": .topicFollowContext(idOrSlug: "follow-context-exact"),
    "native.topics.follow-context.lower-bound-page": .topicFollowContext(idOrSlug: "follow-context-lower-bound"),
    "native.topics.follow-context.continuation-page": .topicFollowContext(
        idOrSlug: "follow-context-lower-bound",
        after: "fixture-topic-follower-cursor"
    )
]
