import VouchaAPI
import VouchaModels
import XCTest

/// Null-valued optional fields are omitted when a DTO re-encodes, so they are ignored per post id.
private func postNullFields(_ ids: [String]) -> Set<String> {
    Set(ids.flatMap { id in
        ["clearance_status", "slug", "created_by", "created_by_id"].map { "posts.\(id).\($0)" }
    })
}

private let threadNullFields: Set<String> = [
    "page_info.end_cursor",
    "page_info.start_cursor",
    "results.__entity_type",
    "results.id",
    "results.ranking",
    "results.search_vector_ts"
]

private func threadPage(_ id: String, posts: [String]) -> RegisteredFixture {
    RegisteredFixture(id: id) {
        try assertFixtureCoversDTO(
            $0,
            as: PostThreadEnvelope.self,
            ignoring: threadNullFields.union(postNullFields(posts))
        )
    }
}

private func postFeed(_ id: String) -> RegisteredFixture {
    RegisteredFixture(id: id) {
        try assertFixtureCoversDTO(
            $0,
            as: UserProfilePostFeedResponse.self,
            ignoring: ["bookmarks", "communities", "results.__entity_type"]
        )
    }
}

private func rssItemFeed(_ id: String, extra: Set<String> = []) -> RegisteredFixture {
    RegisteredFixture(id: id) {
        try assertFixtureCoversDTO($0, as: RssFeedItemFeedResponse.self, ignoring: extra)
    }
}

private let threadPrefix = "70000000-0000-7000-8000-0000000054"

let nativeContentFixtureCoverage: [RegisteredFixture] = experienceProfileFixtureCoverage + [
    threadPage("native.comments.descendants.default", posts: ["01", "02", "03"].map { threadPrefix + $0 }),
    threadPage("native.comments.descendants.short-continuation", posts: ["31", "34"].map { threadPrefix + $0 }),
    threadPage("native.comments.descendants.empty-continuation", posts: ["33", "35"].map { threadPrefix + $0 }),
    threadPage("native.comments.descendants.after-filtered-head", posts: ["36", "37"].map { threadPrefix + $0 }),
    threadPage("native.comments.descendants.expand-preview-child", posts: ["37", "38"].map { threadPrefix + $0 }),
    RegisteredFixture(id: "native.posts.staff-proof.review") {
        let status = try makeVouchaDecoder().decode(StaffProofStatus.self, from: ApiFixtureLoader.data($0))
        XCTAssertTrue(status.hasProof)
        XCTAssertTrue(status.canVerify)
        XCTAssertFalse(status.legalHold)
        XCTAssertFalse(status.proofVerified)
        XCTAssertNil(status.proofRequestedUntil)
        XCTAssertNotNil(status.proofFacts)
        XCTAssertEqual(status.proofId, "70000000-0000-7000-8000-000000005544")
    },
    RegisteredFixture(id: "native.posts.staff-proof.verify") {
        XCTAssertTrue(try JSONSerialization.jsonObject(
            with: ApiFixtureLoader.data($0),
            options: .fragmentsAllowed
        ) is NSNull)
    },
    RegisteredFixture(id: "native.posts.author-proof.requested") {
        let status = try makeVouchaDecoder().decode(AuthorProofStatus.self, from: ApiFixtureLoader.data($0))
        XCTAssertFalse(status.hasProof)
        XCTAssertFalse(status.legalHold)
        XCTAssertNotNil(status.proofRequestedUntil)
    },
    RegisteredFixture(id: "native.posts.author-proof.attached") {
        let status = try makeVouchaDecoder().decode(AuthorProofStatus.self, from: ApiFixtureLoader.data($0))
        XCTAssertTrue(status.hasProof)
        XCTAssertFalse(status.legalHold)
        XCTAssertNil(status.proofRequestedUntil)
    },
    RegisteredFixture(id: "native.posts.experience-referral") {
        try assertFixtureCoversDTO(
            $0,
            as: PostEnvelope.self,
            ignoring: [
                "communities",
                "election_vote",
                "post.structured_data.topic_ids"
            ]
        )
    },
    RegisteredFixture(id: "native.posts.review-editable-experiences") {
        try assertFixtureCoversDTO(
            $0, as: PostEnvelope.self,
            ignoring: [
                "communities", "election_vote",
                "review_editable_linked_experiences.lingua_rs_detected_language",
                "review_linked_experiences.lingua_rs_detected_language"
            ]
        )
    },
    RegisteredFixture(id: "native.posts.review-update-experiences") {
        try assertFixtureCoversDTO($0, as: PostEnvelope.self)
    },
    RegisteredFixture(id: "native.posts.review-linked-experiences") {
        try assertFixtureCoversDTO(
            $0,
            as: PostEnvelope.self,
            ignoring: [
                "communities", "election_vote",
                "review_linked_experiences.series_preview.declared_language",
                "review_linked_experiences.series_preview.slug"
            ]
        )
    },
    RegisteredFixture(id: "native.posts.hacker-news.detail") {
        try assertFixtureCoversDTO(
            $0,
            as: PostEnvelope.self,
            ignoring: ["communities", "post.clearance_status"]
        )
    },
    RegisteredFixture(id: "native.rss-feed-items.hacker-news.detail") {
        try assertFixtureCoversDTO(
            $0,
            as: RssFeedItemDetailResponse.self,
            ignoring: ["rss_feed_item.lingua_rs_detected_language"]
        )
    },
    postFeed("native.posts.hacker-news.filtered"),
    postFeed("native.posts.time-range.all"),
    postFeed("native.posts.time-range.explicit-week"),
    rssItemFeed("native.rss-feed-items.hacker-news.list", extra: ["bookmarks"]),
    rssItemFeed(
        "native.podcast-episodes.hacker-news.list",
        extra: [
            "rss_feed_items.episode-1.data.chapters_type",
            "rss_feed_items.episode-1.data.chapters_url",
            "rss_feed_items.episode-1.data.enclosure_length",
            "rss_feed_items.episode-1.rss_feed.podcast_show.description",
            "rss_feed_items.episode-1.rss_feed.podcast_show.is_explicit",
            "rss_feed_items.episode-1.rss_feed.podcast_show.itunes_author",
            "rss_feed_items.episode-1.rss_feed.podcast_show.itunes_owner_name",
            "rss_feed_items.episode-1.rss_feed.podcast_show.itunes_type"
        ]
    ),
    rssItemFeed("native.rss-personal.one-day"),
    rssItemFeed("native.rss-personal.seven-day.1m"),
    rssItemFeed("native.rss-personal.seven-day.1y"),
    rssItemFeed("native.rss-personal.seven-day.all"),
    rssItemFeed("native.rss-personal.union.first-page"),
    rssItemFeed("native.rss-personal.union.next-page"),
    RegisteredFixture(id: "native.landing-page-analytics.pending") {
        try assertFixtureCoversDTO($0, as: LandingPageAnalyticsResponse.self, ignoring: ["analytics.computed_at"])
    }
] + nativeLifecycleFixtureCoverage

private let nullTimestampFields: Set<String> = [
    "import.completed_at",
    "topic_merge.completed_at",
    "topic_merge.error_code"
]

private func lifecycle(_ id: String, as type: (some Codable).Type) -> RegisteredFixture {
    RegisteredFixture(id: id) {
        try assertFixtureCoversDTO($0, as: type, ignoring: nullTimestampFields)
    }
}

private let nativeLifecycleFixtureCoverage: [RegisteredFixture] = [
    lifecycle("native.rss-feeds.create.accepted", as: RssFeedImportSubmission.self),
    lifecycle("native.rss-feeds.create.status.pending", as: RssFeedImportStatus.self),
    lifecycle("native.rss-feeds.create.status.completed", as: RssFeedImportStatus.self),
    lifecycle("native.rss-feeds.create.status.failed", as: RssFeedImportStatus.self),
    lifecycle("native.rss-feeds.delete.accepted", as: DecodedJSONValue.self),
    lifecycle("native.rss-feeds.delete.retained-import-conflict", as: DecodedJSONValue.self),
    lifecycle("native.topics.merge.accepted", as: TopicMergeEnvelope.self),
    lifecycle("native.topics.merge.status.queued", as: TopicMergeEnvelope.self),
    lifecycle("native.topics.merge.status.running", as: TopicMergeEnvelope.self),
    lifecycle("native.topics.merge.status.completed", as: TopicMergeEnvelope.self),
    lifecycle("native.topics.merge.status.failed", as: TopicMergeEnvelope.self)
]
