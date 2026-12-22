import Foundation
@testable import VouchaAPI
import VouchaModels
import XCTest

let relationLimitFixtureCoverage: [RegisteredFixture] = [
    "native.relation-limits.topic-follow.conflict",
    "native.relation-limits.rss-subscribe.conflict"
].map { id in
    RegisteredFixture(id: id) {
        let data = ApiFixtureLoader.data($0)
        let payload = try JSONDecoder().decode(APIErrorPayload.self, from: data)
        XCTAssertEqual(payload.code, "RELATION_LIMIT_REACHED")
        XCTAssertEqual(JsonKeyPaths.extract(data), Set(["code", "message"]))
    }
} + [
    RegisteredFixture(id: "native.relation-limits.topics.import.skipped") {
        try assertFixtureCoversDTO($0, as: TopicImportResponse.self)
        let response = try makeVouchaDecoder().decode(TopicImportResponse.self, from: ApiFixtureLoader.data($0))
        XCTAssertEqual(response.results.map(\.status), [.skipped])
        XCTAssertEqual(response.results.map(\.errorCode), [.relationLimitReached])
    },
    RegisteredFixture(id: "native.relation-limits.rss-feeds.import.skipped") {
        try assertFixtureCoversDTO($0, as: RssFeedImportStatus.self)
        let status = try makeVouchaDecoder().decode(RssFeedImportStatus.self, from: ApiFixtureLoader.data($0))
        XCTAssertEqual(status.import.skippedRows, 1)
        XCTAssertEqual(status.rows.map(\.errorCode), [.relationLimitReached])
    }
]

let relationLimitFixtureEndpoints: [String: Endpoint] = [
    "native.relation-limits.topic-follow.conflict": .bookmark(
        entityType: "topic", entityId: "70000000-0000-7000-8000-000000005381", predicate: "follow"
    ),
    "native.relation-limits.rss-subscribe.conflict": .bookmark(
        entityType: "rss_feed", entityId: "70000000-0000-7000-8000-000000005382", predicate: "subscribe"
    ),
    "native.relation-limits.topics.import.skipped": .importTopics(["Local News"]),
    "native.relation-limits.rss-feeds.import.skipped": .rssFeedImportStatus(
        importId: "70000000-0000-7000-8000-000000005383"
    )
]
