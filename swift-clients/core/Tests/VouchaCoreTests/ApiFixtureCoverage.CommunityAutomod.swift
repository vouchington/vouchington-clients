import VouchaAPI
import VouchaModels

/// Null in this fixture, so re-encoding drops them, except the DTO's undecoded `moderation_transparency_community_id`.
private let unreadModlogPostPaths: [String] = (9_870 ... 9_875).flatMap { suffix in
    [
        "admin_import_batch_id", "agent_moderation_id", "backfill_key", "community_application_id",
        "hostname_crawler_configuration_id", "moderation_appeal_id", "moderation_transparency_community_id",
        "oauth_client_id", "operation_request_action_id", "queue_name", "reason", "report_abuse_penalty_id",
        "report_id", "report_integrity_flag_id", "review_dispute_id", "rss_category_text", "scheduled_job_key",
        "target_user_id", "topic_claim_id", "topic_id", "user_moderator_note_id"
    ].map { "moderator_actions.70000000-0000-7000-8000-00000000\(suffix).\($0)" }
} + (9_842 ... 9_843).flatMap { suffix in
    [
        "display_account", "lingua_rs_detected_language", "profile_image_id", "profile_image_placement",
        "public_verified_name_display", "verification_status", "verified_display_name"
    ].map { "users.70000000-0000-7000-8000-00000000\(suffix).\($0)" }
}

let communityAutomodFixtureCoverage: [RegisteredFixture] = [
    RegisteredFixture(id: "web.communities.classifier-slot.default") {
        try assertFixtureCoversDTO($0, as: ClassifierSlotResponse.self)
    },
    RegisteredFixture(id: "web.communities.classifier-slot.claim") {
        try assertFixtureCoversDTO($0, as: ClassifierSlotResponse.self)
    },
    RegisteredFixture(id: "web.communities.classifier-slot.release") {
        try assertFixtureCoversDTO($0, as: ClassifierSlotResponse.self)
    },
    RegisteredFixture(id: "native.communities.moderation-queue.held.default") {
        try assertFixtureCoversDTO(
            $0,
            as: CommunityModerationQueueResponse.self,
            ignoring: ["entries.resolver_display_name", "entries.resolver_username"]
        )
    },
    RegisteredFixture(id: "native.communities.moderation-queue.waiting") {
        try assertFixtureCoversDTO(
            $0,
            as: CommunityModerationQueueResponse.self,
            ignoring: ["entries.resolver_display_name", "entries.resolver_username"]
        )
    },
    RegisteredFixture(id: "native.community.pending-reports.waiting") {
        try assertFixtureCoversDTO($0, as: CommunityPendingReportsResponse.self)
    },
    RegisteredFixture(id: "native.communities.modlog.posts") {
        try assertFixtureCoversDTO($0, as: CommunityModlogResponse.self, ignoring: Set(unreadModlogPostPaths))
    },
    RegisteredFixture(id: "native.communities.automod-feedback.create.not-applied") {
        try assertFixtureCoversDTO($0, as: CommunityAutomodFeedbackResponse.self)
    }
]

let communityAutomodFixtureEndpoints: [String: Endpoint] = [
    "native.communities.moderation-queue.held.default": .communityModerationQueue(
        idOrSlug: "test-community", limit: 1, source: .communityReview
    ),
    "native.communities.moderation-queue.waiting": .communityModerationQueue(
        idOrSlug: "test-community", limit: 2, source: .communityReview
    ),
    "native.community.pending-reports.waiting": .communityPendingReports(
        idOrSlug: "fixture-community", limit: 1
    ),
    "native.communities.modlog.posts": .communityModlog(idOrSlug: "test-community"),
    "native.communities.automod-feedback.create.not-applied": .recordCommunityAutomodFeedback(
        idOrSlug: "test-community",
        sourceKey: "agent_moderation:70000000-0000-7000-8000-000000009845",
        outcome: .falsePositive,
        action: .reinstate
    )
]
