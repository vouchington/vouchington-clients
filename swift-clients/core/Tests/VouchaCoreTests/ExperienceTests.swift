import Foundation
import VouchaAPI
import VouchaModels
import VouchaTestSupport
import XCTest

final class ExperienceTests: XCTestCase {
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
            XCTAssertEqual(post.experienceSummary, key.replacingOccurrences(of: "_", with: " ") + " · pending")
        }
        row["experience_template_key"] = NSNull()
        row["structured_data"] = [
            "outcome_text": "Worked well", "application_date": "2026-02-01", "occurred_precision": "month"
        ]
        XCTAssertEqual(try decode(row).experienceSummary, "Worked well · 2026-02")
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
