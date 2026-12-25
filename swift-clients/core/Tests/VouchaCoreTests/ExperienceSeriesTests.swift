import Foundation
@testable import VouchaAPI
import VouchaModels
import VouchaTestSupport
import XCTest

/// The producer publishes no series fixture, so these add the series fields to a feed fixture row.
final class ExperienceSeriesTests: XCTestCase {
    func testEnvelopeCarriesNeighborsAndFollowUpContext() throws {
        let envelope = try envelope()

        XCTAssertEqual(envelope.post.experienceSeriesNeighbors?.previous.map(\.path), ["/experience/p0"])
        XCTAssertEqual(envelope.post.experienceSeriesNeighbors?.next.map(\.path), ["/experience/p2"])
        XCTAssertEqual(envelope.post.canFollowExperienceSeries, true)
        XCTAssertEqual(envelope.experienceSubject?.individualId, "individual-1")
    }

    func testFirstAndLastEntriesKeepOneSideEmptyAndAPostWithoutASeriesHasNone() throws {
        let entry = [member("p2")]
        let first = try envelope(["experience_series_neighbors": ["previous": [], "next": entry]]).post
        let last = try envelope(["experience_series_neighbors": ["previous": entry, "next": []]]).post
        let none = try envelope(["experience_series_neighbors": NSNull()]).post

        XCTAssertEqual(first.experienceSeriesNeighbors?.previous.count, 0)
        XCTAssertEqual(first.experienceSeriesNeighbors?.next.count, 1)
        XCTAssertEqual(last.experienceSeriesNeighbors?.previous.count, 1)
        XCTAssertEqual(last.experienceSeriesNeighbors?.next.count, 0)
        XCTAssertNil(none.experienceSeriesNeighbors)
        XCTAssertEqual(none.experienceSeriesLatest, [])
    }

    func testFollowUpNeedsPermissionASubjectAndATemplateTheComposerCreates() throws {
        let followUp = try XCTUnwrap(ExperienceFollowUp(envelope: envelope()))
        XCTAssertEqual(followUp.postId, "p1")
        XCTAssertEqual(followUp.templateKey, .bankAccount)
        XCTAssertTrue(followUp.isAnonymous)

        XCTAssertNil(try ExperienceFollowUp(envelope: envelope(["can_add_experience_follow_up": NSNull()])))
        XCTAssertNil(try ExperienceFollowUp(envelope: envelope(["experience_template_key": "mortgage"])))
        let freeForm = try ExperienceFollowUp(envelope: envelope(["experience_template_key": NSNull()]))
        XCTAssertNotNil(freeForm)
        XCTAssertNil(freeForm?.templateKey)
        XCTAssertNil(try ExperienceFollowUp(envelope: envelope(subject: false)))
    }

    func testCreateBodyCarriesTheSeriesLinkSubjectAndAnonymity() throws {
        let followUp = try XCTUnwrap(ExperienceFollowUp(envelope: envelope()))
        let endpoint = Endpoint.createPost(
            postType: .experience, title: "Second", markdown: "Body", isAnonymous: followUp.isAnonymous,
            experienceTemplateKey: followUp.templateKey, followUp: followUp, idempotencyKey: "key"
        )
        let encoder = JSONEncoder()
        encoder.keyEncodingStrategy = .convertToSnakeCase
        let payload = try XCTUnwrap(endpoint.body)
        let body = try XCTUnwrap(JSONSerialization.jsonObject(with: encoder.encode(payload)) as? [String: Any])

        XCTAssertEqual(body["follow_up_to_post_id"] as? String, "p1")
        XCTAssertEqual(body["subject_individual_id"] as? String, "individual-1")
        XCTAssertEqual(body["is_anonymous"] as? Bool, true)
    }

    func testAnEditedCopyKeepsTheSeriesControlsTheEditResponseOmits() throws {
        let loaded = try envelope().post
        var edited = try envelope([
            "experience_series_neighbors": NSNull(), "can_add_experience_follow_up": NSNull(),
            "can_follow_experience_series": NSNull(), "experience_template_key": NSNull()
        ]).post

        edited.inheritExperience(from: loaded)

        XCTAssertTrue(edited.offersExperienceFollowUp)
        XCTAssertEqual(edited.canFollowExperienceSeries, true)
        XCTAssertEqual(edited.experienceSeriesNeighbors, loaded.experienceSeriesNeighbors)
    }

    func testLatestIsHiddenWhenItListsOnlyThisPost() throws {
        let alone = try envelope(["experience_series_preview": [member("p1")]]).post
        let others = try envelope(["experience_series_preview": [member("p2"), member("p1")]]).post

        XCTAssertEqual(alone.experienceSeriesLatest, [])
        XCTAssertEqual(others.experienceSeriesLatest.map(\.id), ["p2", "p1"])
    }

    func testRelationshipsPageWithoutATitleAndRemovePaths() throws {
        let page = try JSONDecoder.vouchaFixtureDecoder.decode(
            Page<ExperienceSeriesRelationship>.self,
            from: Data("""
            {"results":[{"id":"r1","title":null,"declared_language":null,"lingua_rs_detected_language":null,
            "followed_at":"2026-01-02T03:04:05.000Z","subscribed_at":null}],
            "page_info":{"has_next_page":true,"end_cursor":"next"}}
            """.utf8)
        )

        XCTAssertNil(page.results[0].title)
        XCTAssertTrue(page.results[0].isActive)
        XCTAssertNil(page.results[0].subscribedAt)
        let list = Endpoint.experienceSeriesRelationships(after: "next")
        XCTAssertEqual(list.path, "/api/v1/my/experience-series")
        XCTAssertTrue(list.queryItems.contains(URLQueryItem(name: "after", value: "next")))
        let remove = Endpoint.removeExperienceSeriesRelationship(id: "r1", predicate: "subscribe")
        XCTAssertEqual(remove.method, .DELETE)
        XCTAssertEqual(remove.path, "/api/v1/my/experience-series/r1/subscribe")
    }

    private func member(_ id: String, slug: String? = nil) -> [String: Any] {
        [
            "id": id, "title": "Attempt", "slug": slug as Any? ?? NSNull(),
            "declared_language": NSNull(), "lingua_rs_detected_language": NSNull()
        ]
    }

    private func envelope(_ overrides: [String: Any] = [:], subject: Bool = true) throws -> PostEnvelope {
        let feed = try XCTUnwrap(JSONSerialization.jsonObject(
            with: ApiFixtureLoader.data("swift.posts.feed.default")
        ) as? [String: Any])
        var post = try XCTUnwrap((feed["posts"] as? [String: [String: Any]])?["p1"])
        post["post_type"] = "experience"
        post["is_anonymous"] = true
        post["experience_template_key"] = "bank_account"
        post["can_add_experience_follow_up"] = true
        post["can_follow_experience_series"] = true
        post["experience_series_neighbors"] = [
            "previous": [member("p0", slug: "first-try")], "next": [member("p2", slug: "third")]
        ]
        post.merge(overrides) { _, new in new }
        var json: [String: Any] = ["post": post]
        if subject {
            json["experience_subject"] = ["individual_id": "individual-1", "is_self": true]
        }
        return try JSONDecoder.vouchaFixtureDecoder.decode(
            PostEnvelope.self, from: JSONSerialization.data(withJSONObject: json)
        )
    }
}
