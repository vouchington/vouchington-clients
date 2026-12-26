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

    /// The producer publishes no fixture of these, so the shape follows its `ReviewLinkedExperiences` contract.
    func testALinkedExperienceDecodesWithItsSeriesAndOpensByID() throws {
        let linked = try JSONDecoder.vouchaFixtureDecoder.decode(
            ReviewLinkedExperience.self,
            from: Data("""
            {"id":"e1","title":"Applied","lingua_rs_detected_language":"en",
            "series_preview":[{"id":"e3","title":"Followed up","slug":null}]}
            """.utf8)
        )

        XCTAssertEqual(linked.path, "/experience/e1")
        XCTAssertEqual(linked.seriesPreview?.map(\.id), ["e3"])
        XCTAssertNil(ReviewLinkedExperience(id: "e2", title: "", linguaRsDetectedLanguage: nil).seriesPreview)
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
