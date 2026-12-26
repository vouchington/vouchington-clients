import Foundation
@testable import VouchaAPI
import VouchaModels
import VouchaTestSupport
import XCTest

final class ReviewLinkedExperienceTests: XCTestCase {
    func testAuthorExperiencesAsksForTheMembersOwnNewestFirst() {
        let first = Endpoint.authorExperiences(creatorId: "user-1")
        let next = Endpoint.authorExperiences(creatorId: "user-1", after: "c1")

        XCTAssertEqual(first.path, "/api/v1/posts")
        XCTAssertEqual(
            first.queryItems.map { "\($0.name)=\($0.value ?? "")" },
            ["creator=user-1", "post_types=experience", "sort=new", "time_range=all"]
        )
        XCTAssertEqual(next.queryItems.last, URLQueryItem(name: "after", value: "c1"))
    }

    func testAPageOfTheProducersExperiencesDecodes() throws {
        let page = try JSONDecoder.vouchaFixtureDecoder.decode(
            AuthorExperiencesPage.self, from: ApiFixtureLoader.data("native.topics.experiences.list")
        )

        XCTAssertEqual(page.results.count, 4)
        XCTAssertFalse(page.pageInfo.hasNextPage)
        XCTAssertEqual(page.posts[page.results[0].entityId]?.title, "Still waiting for an answer")
    }

    func testALinkedExperienceDecodesWithItsSeriesAndOpensByID() throws {
        let envelope = try JSONDecoder.vouchaFixtureDecoder.decode(
            PostEnvelope.self,
            from: ApiFixtureLoader.data("native.posts.review-linked-experiences")
        )
        let links = try XCTUnwrap(envelope.reviewLinkedExperiences)
        let first = try XCTUnwrap(links.first)
        let last = try XCTUnwrap(links.last)

        XCTAssertEqual(first.path, "/experience/70000000-0000-7000-8000-000000005602")
        XCTAssertNil(first.linguaRsDetectedLanguage)
        XCTAssertEqual(last.linguaRsDetectedLanguage, "ar")
        XCTAssertEqual(first.seriesPreview?.map(\.id), [
            "70000000-0000-7000-8000-000000005603", first.id, last.id
        ])
        XCTAssertEqual(last.seriesPreview, first.seriesPreview)
    }

    func testALinkedExperienceCanHaveNoSeries() throws {
        let fixture = try XCTUnwrap(JSONSerialization.jsonObject(
            with: ApiFixtureLoader.data("native.posts.review-linked-experiences")
        ) as? [String: Any])
        var link = try XCTUnwrap((fixture["review_linked_experiences"] as? [[String: Any]])?.first)
        link.removeValue(forKey: "series_preview")
        let decoded = try JSONDecoder.vouchaFixtureDecoder.decode(
            ReviewLinkedExperience.self, from: JSONSerialization.data(withJSONObject: link)
        )

        XCTAssertNil(decoded.seriesPreview)
        XCTAssertEqual(decoded.title, "Applied")
    }

    func testAReviewSendsTheExperiencesItLinks() throws {
        for endpoint in [
            Endpoint.createPost(
                postType: .review, title: "T", markdown: "M", reviewExperienceIds: ["e1"], idempotencyKey: "k"
            ),
            Endpoint.createCommunityPost(
                communityIdOrSlug: "cards", postType: .review, title: "T", markdown: "M",
                reviewExperienceIds: ["e1"], idempotencyKey: "k"
            )
        ] {
            let encoder = JSONEncoder()
            encoder.keyEncodingStrategy = .convertToSnakeCase
            let payload = try XCTUnwrap(endpoint.body)
            let body = try JSONSerialization.jsonObject(with: encoder.encode(payload)) as? [String: Any]
            XCTAssertEqual(body?["review_experience_ids"] as? [String], ["e1"])
        }
    }
}
