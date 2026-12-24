import Foundation
@testable import VouchaAPI
import VouchaModels
import VouchaTestSupport
import XCTest

final class ExperienceTests: XCTestCase {
    func testExperienceFiltersUseContractQueryNames() {
        let query = NativePostBrowseQuery(
            sort: "new", timeRange: "all", topic: .experienceTopic("topic-1"),
            hasHackerNewsReferences: false, postTypes: "experience",
            experienceTemplateKey: "credit_card", experienceResult: "approved", experienceCreditScoreRange: "740-799"
        )
        let items = query.queryItems(after: "next")
        XCTAssertTrue(items.contains(URLQueryItem(name: "experience_topic", value: "topic-1")))
        XCTAssertTrue(items.contains(URLQueryItem(name: "experience_template_key", value: "credit_card")))
        XCTAssertTrue(items.contains(URLQueryItem(name: "experience_result", value: "approved")))
        XCTAssertTrue(items.contains(URLQueryItem(name: "experience_credit_score_range", value: "740-799")))
        XCTAssertTrue(items.contains(URLQueryItem(name: "after", value: "next")))
    }

    func testPostSummariesWithOptionalFinancialContext() throws {
        let feed = try XCTUnwrap(JSONSerialization.jsonObject(
            with: ApiFixtureLoader.data("swift.posts.feed.default")
        ) as? [String: Any])
        let posts = try XCTUnwrap(feed["posts"] as? [String: [String: Any]])
        var row = try XCTUnwrap(posts["p1"])
        let member: [String: Any] = [
            "id": "11111111-1111-4111-8111-111111111111", "title": "First attempt",
            "slug": NSNull(), "declared_language": NSNull(), "lingua_rs_detected_language": NSNull()
        ]
        row["post_type"] = "experience"
        row["experience_series_preview"] = [member]
        row["experience_series_neighbors"] = ["previous": [member], "next": []]
        for key in [
            "credit_card", "bank_account", "airline_loyalty", "university", "employer",
            "citizenship_visa", "property_management"
        ] {
            row["experience_template_key"] = key
            row["structured_data"] = ["result": "pending"]
            let post = try decode(row)
            XCTAssertEqual(post.postType, .experience)
            XCTAssertEqual(post.experienceTemplateKey, key)
            XCTAssertEqual(post.structuredData?.result, "pending")
        }
        row["experience_template_key"] = NSNull()
        row["structured_data"] = [
            "outcome_text": "Worked well", "application_date": "2026-02-01", "occurred_precision": "month"
        ]
        let details = try XCTUnwrap(decode(row).structuredData)
        XCTAssertEqual(details.outcomeText, "Worked well")
        XCTAssertEqual(details.applicationDate, "2026-02-01")
        XCTAssertEqual(details.occurredPrecision, "month")
    }

    func testReviewWithLinkedExperienceSeriesPreview() throws {
        let feed = try XCTUnwrap(JSONSerialization.jsonObject(
            with: ApiFixtureLoader.data("swift.posts.feed.default")
        ) as? [String: Any])
        let posts = try XCTUnwrap(feed["posts"] as? [String: [String: Any]])
        var row = try XCTUnwrap(posts["p1"])
        row["post_type"] = "review"
        row["review_linked_experiences"] = [[
            "id": "exp-1", "title": "Application", "lingua_rs_detected_language": NSNull(),
            "series_preview": [[
                "id": "11111111-1111-4111-8111-111111111111", "title": "First attempt",
                "slug": NSNull(), "declared_language": NSNull(), "lingua_rs_detected_language": NSNull()
            ]]
        ]]
        let post = try decode(row)
        XCTAssertEqual(post.postType, .review)
        XCTAssertEqual(post.title, "Fixture post")
    }

    func testFinancialSubmissionRequiresCurrentFieldsButNotScore() {
        let json = """
        {"topic_ids":["11111111-1111-4111-8111-111111111111"],"application_date":"2026-01-15",
         "result":"approved","attempt":"apply"}
        """
        for key in [ExperienceTemplateKey.creditCard, .bankAccount] {
            XCTAssertTrue(key.acceptsSubmission(json))
            XCTAssertFalse(key.acceptsSubmission(json.replacingOccurrences(of: "apply", with: "retention_call")))
            XCTAssertFalse(key.acceptsSubmission(json.replacingOccurrences(of: "attempt", with: "vertical")))
        }
    }

    private func decode(_ row: [String: Any]) throws -> Post {
        try JSONDecoder.vouchaFixtureDecoder.decode(Post.self, from: JSONSerialization.data(withJSONObject: row))
    }
}
