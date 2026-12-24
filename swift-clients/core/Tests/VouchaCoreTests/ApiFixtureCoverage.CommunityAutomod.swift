import VouchaAPI
import VouchaModels

let communityAutomodFixtureCoverage: [RegisteredFixture] = [
    RegisteredFixture(id: "native.communities.moderation-queue.held.default") {
        try assertFixtureCoversDTO(
            $0,
            as: CommunityModerationQueueResponse.self,
            ignoring: ["entries.resolver_display_name", "entries.resolver_username"]
        )
    }
]

let communityAutomodFixtureEndpoints: [String: Endpoint] = [
    "native.communities.moderation-queue.held.default": .communityModerationQueue(
        idOrSlug: "test-community", limit: 1, source: .communityReview
    )
]
