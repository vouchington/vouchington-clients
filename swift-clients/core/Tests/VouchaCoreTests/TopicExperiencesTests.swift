import Foundation
@testable import VouchaAPI
@testable import VouchaModels
import XCTest

final class TopicExperiencesTests: XCTestCase {
    func testSummaryKeepsOutcomeCodesAndOrdersByCountThenOutcomeWithFreeForm() throws {
        let response: TopicExperienceSummaryResponse = try decode(
            #"{"experience_summary":{"outcome_counts":{"denied":2,"counter_offer":5,"approved":2},"free_form_count":2}}"#
        )
        let counts = response.experienceSummary.orderedCounts
        XCTAssertEqual(counts.map(\.outcome), ["counter_offer", nil, "approved", "denied"])
        XCTAssertEqual(counts.map(\.count), [5, 2, 2, 2])
    }

    func testSummaryWithoutReportsHasNothingToShow() throws {
        let response: TopicExperienceSummaryResponse = try decode(
            #"{"experience_summary":{"outcome_counts":{},"free_form_count":0}}"#
        )
        XCTAssertTrue(response.experienceSummary.orderedCounts.isEmpty)
    }

    func testPageRowsFollowServerOrderAndLeaveOutHiddenAndOtherPosts() throws {
        let page: TopicExperiencePage = try decode("""
        {"results":[{"id":"r2","entity_id":"two"},{"id":"one"},{"id":"hidden"},{"id":"talk"},{"id":"gone"}],
         "page_info":{"has_next_page":false,"end_cursor":null},
         "posts":{
          "one":{"id":"one","post_type":"experience","title":"First"},
          "two":{"id":"two","slug":"second","post_type":"experience","title":"Second",
                 "lingua_rs_detected_language":"fr"},
          "hidden":{"id":"hidden","post_type":"experience","title":"Hidden"},
          "talk":{"id":"talk","post_type":"discussion","title":"Talk"}},
         "post_experience_facts":{"two":{"outcome":"approved","outcome_text":"Got it",
          "occurred_on":"2026-03-01","occurred_precision":"month"}},
         "bookmarks":{"hidden":{"hide":true},"one":{"save":true}}}
        """)
        let rows = page.rows
        XCTAssertEqual(rows.map(\.id), ["two", "one"])
        XCTAssertEqual(rows[0].slug, "second")
        XCTAssertEqual(rows[0].detectedLanguage, "fr")
        XCTAssertEqual(rows[0].outcome, "approved")
        XCTAssertEqual(rows[0].outcomeText, "Got it")
        XCTAssertEqual(rows[0].occurredOn, "2026-03-01")
        XCTAssertTrue(rows[0].monthOnly)
        XCTAssertNil(rows[1].outcome)
        XCTAssertNil(rows[1].occurredOn)
    }

    func testProducerSummaryCountsTheFreeFormReportAndNotThePendingOne() throws {
        let response = try makeVouchaDecoder().decode(
            TopicExperienceSummaryResponse.self,
            from: ApiFixtureLoader.data("native.topics.experiences.summary")
        )
        let counts = response.experienceSummary.orderedCounts
        XCTAssertEqual(counts.map(\.outcome), [nil, "approved", "denied"])
        XCTAssertEqual(counts.map(\.count), [1, 1, 1])
    }

    func testProducerPageRowsCarryEveryFactTheListShows() throws {
        let page = try makeVouchaDecoder().decode(
            TopicExperiencePage.self,
            from: ApiFixtureLoader.data("native.topics.experiences.list")
        )
        let rows = Dictionary(uniqueKeysWithValues: page.rows.map { ($0.id.suffix(4), $0) })
        XCTAssertEqual(rows.count, 4)
        XCTAssertEqual(rows["1111"]?.outcome, "approved")
        XCTAssertEqual(rows["1111"]?.occurredOn, "2026-06-15")
        XCTAssertEqual(rows["1111"]?.monthOnly, false)
        XCTAssertEqual(rows["1112"]?.outcome, "denied")
        XCTAssertEqual(rows["1112"]?.detectedLanguage, "fr")
        XCTAssertEqual(rows["1112"]?.monthOnly, true)
        XCTAssertNil(rows["1113"]?.outcome)
        XCTAssertEqual(rows["1113"]?.outcomeText, "Received the credit")
        XCTAssertEqual(rows["1114"]?.outcome, "pending")
        XCTAssertNil(rows["1114"]?.occurredOn)
        XCTAssertFalse(page.pageInfo.hasNextPage)
    }

    func testTimelinePlacesDatedRowsByDateInLanesAndKeepsUndatedApart() {
        let timeline = TopicExperienceTimeline(rows: [
            row("late", "approved", "2026-01-21"),
            row("undated", nil, nil),
            row("early", "denied", "2026-01-01"),
            row("near", "denied", "2026-01-02")
        ])
        XCTAssertEqual(timeline.points.map(\.id), ["early", "near", "late"])
        XCTAssertEqual(timeline.points.map(\.position), [5, 9.5, 95])
        XCTAssertEqual(timeline.points.map(\.lane), [0, 1, 0])
        XCTAssertEqual(timeline.laneCount, 2)
        XCTAssertEqual(timeline.earliest?.id, "early")
        XCTAssertEqual(timeline.latest?.id, "late")
        XCTAssertEqual(timeline.undated.map(\.id), ["undated"])
        XCTAssertEqual(timeline.outcomes, ["approved", nil, "denied"])
    }

    func testTimelineCentersASingleDayAndNamesItOnce() {
        let timeline = TopicExperienceTimeline(rows: [row("only", nil, "2026-01-01")])
        XCTAssertEqual(timeline.points.map(\.position), [50])
        XCTAssertEqual(timeline.earliest?.id, "only")
        XCTAssertNil(timeline.latest)
    }

    func testSummaryEndpointEncodesTheTopicAsOnePathSegment() {
        XCTAssertEqual(
            Endpoint.topicExperienceSummary(idOrSlug: "a/b").path,
            "/api/v1/topics/a%2Fb/experience-summary"
        )
    }

    private func decode<T: Decodable>(_ json: String) throws -> T {
        let decoder = JSONDecoder()
        decoder.keyDecodingStrategy = .convertFromSnakeCase
        return try decoder.decode(T.self, from: Data(json.utf8))
    }

    private func row(_ id: String, _ outcome: String?, _ date: String?) -> TopicExperienceRow {
        TopicExperienceRow(
            id: id, slug: nil, title: nil, declaredLanguage: nil, detectedLanguage: nil,
            outcome: outcome, outcomeText: nil, occurredOn: date, monthOnly: false
        )
    }
}
