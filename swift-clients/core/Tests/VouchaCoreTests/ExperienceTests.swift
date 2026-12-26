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
            XCTAssertTrue(ExperienceSubmission.accepts(json, template: key))
            XCTAssertFalse(ExperienceSubmission.accepts(
                json.replacingOccurrences(of: "apply", with: "retention_call"), template: key
            ))
            XCTAssertFalse(ExperienceSubmission.accepts(
                json.replacingOccurrences(of: "attempt", with: "vertical"), template: key
            ))
        }
    }

    func testEachOtherTemplateNeedsItsFieldsAndRefusesFinancialOnes() throws {
        let attempts: [(ExperienceTemplateKey, String, String)] = [
            (.airlineLoyalty, "status_match", "approved"),
            (.university, "apply", "waitlisted"),
            (.employer, "apply", "offer"),
            (.citizenshipVisa, "renew", "pending"),
            (.propertyManagement, "maintenance", "completed")
        ]
        for (template, attempt, result) in attempts {
            let fields = [
                "topic_ids": ["11111111-1111-4111-8111-111111111111"], "application_date": "2026-01-15",
                "attempt": attempt, "result": result
            ] as [String: Any]
            XCTAssertTrue(try accepts(fields, template), template.rawValue)
            for name in fields.keys {
                XCTAssertFalse(try accepts(fields.filter { $0.key != name }, template), "\(template) \(name)")
            }
            var priced = fields
            priced["currency"] = "jpy"
            XCTAssertTrue(try accepts(priced, template), template.rawValue)
            for invalid in ["xyz", "USD", " usd ", 5, NSNull()] as [Any] {
                priced["currency"] = invalid
                XCTAssertFalse(try accepts(priced, template), "\(template) \(invalid)")
            }
            let scored = fields.merging(["credit_score_range": "740-799"]) { _, new in new }
            XCTAssertFalse(try accepts(scored, template), template.rawValue)
        }
    }

    func testFreeFormNeedsATopicDateAndOneShortLineAndNoTemplateFields() throws {
        let fields = [
            "topic_ids": ["11111111-1111-4111-8111-111111111111"], "application_date": "2026-01-01",
            "occurred_precision": "month", "outcome_text": String(repeating: "a", count: 140)
        ] as [String: Any]
        XCTAssertTrue(try accepts(fields, nil))
        for name in ["topic_ids", "application_date", "outcome_text"] {
            XCTAssertFalse(try accepts(fields.filter { $0.key != name }, nil), name)
        }
        for override in [
            ["outcome_text": " \n "], ["outcome_text": String(repeating: "a", count: 141)], ["result": "approved"]
        ] {
            XCTAssertFalse(try accepts(fields.merging(override) { _, new in new }, nil), "\(override)")
        }
    }

    private func accepts(_ fields: [String: Any], _ template: ExperienceTemplateKey?) throws -> Bool {
        let data = try JSONSerialization.data(withJSONObject: fields)
        return ExperienceSubmission.accepts(String(decoding: data, as: UTF8.self), template: template)
    }

    private func decode(_ row: [String: Any]) throws -> Post {
        try JSONDecoder.vouchaFixtureDecoder.decode(Post.self, from: JSONSerialization.data(withJSONObject: row))
    }
}
