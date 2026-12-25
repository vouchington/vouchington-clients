import Foundation
import VouchaAPI
import VouchaCore
@testable import VouchaFeatures
import VouchaModels
import XCTest

/// The producer publishes no series fixture, so the responses here are written out.
@MainActor
final class ExperienceSeriesTests: NativeRouteSurfaceViewModelTestCase {
    private let followPath = "/api/v1/bookmarks/experience_series/post-1/follow"

    func testFollowSendsOnceForADoubleTapAndRestoresOnFailure() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/bookmarks/experience_series/post-1"] = (
            Data(#"{"bookmarks":{}}"#.utf8), 200
        )
        CannedFeedURLProtocol.handlers[followPath] = (Data(#"{"bookmark":{}}"#.utf8), 200)
        let model = try ExperienceSeriesFollowModel(client: makeClient(), postId: "post-1")
        await model.load()

        async let first: Void = model.toggle()
        async let second: Void = model.toggle()
        _ = await (first, second)

        XCTAssertTrue(model.isFollowing)
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.filter { $0.path == followPath }.count, 1)

        CannedFeedURLProtocol.handlers[followPath] = (Data(#"{"message":"offline"}"#.utf8), 503)
        await model.toggle()

        XCTAssertTrue(model.isFollowing)
        XCTAssertNotNil(model.errorMessage)
    }

    func testRemovingKeepsTheOtherRelationshipAndAFailureKeepsTheRow() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/my/experience-series"] = (
            Data("""
            {"results":[{"id":"r1","title":"First","declared_language":null,"lingua_rs_detected_language":null,
            "followed_at":"2026-01-02T03:04:05Z","subscribed_at":"2026-01-02T03:04:05Z"}],
            "page_info":{"has_next_page":false,"end_cursor":null}}
            """.utf8), 200
        )
        CannedFeedURLProtocol.handlers["/api/v1/my/experience-series/r1/follow"] = (Data(), 204)
        CannedFeedURLProtocol.handlers["/api/v1/my/experience-series/r1/subscribe"] = (
            Data(#"{"message":"offline"}"#.utf8), 503
        )
        let model = try ExperienceSeriesRelationshipsModel(client: makeClient())
        await model.loadNextPage()

        await model.remove(id: "r1", predicate: "follow")
        XCTAssertNil(model.rows.first?.followedAt)
        XCTAssertNotNil(model.rows.first?.subscribedAt)
        XCTAssertNil(model.errorMessage)

        await model.remove(id: "r1", predicate: "subscribe")
        XCTAssertNotNil(model.rows.first?.subscribedAt)
        XCTAssertNotNil(model.errorMessage)
    }

    func testFollowUpThatTheServerDoesNotOfferReadsAsNotFound() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/posts/post-1"] = (experienceEnvelope(offered: false), 200)
        let model = try ExperienceFollowUpModel(client: makeClient(), anchorId: "post-1")

        await model.load()

        guard case .failed(.api(statusCode: 404, preconditionCode: _)) = model.state else {
            return XCTFail("Expected a refusal")
        }
    }

    func testFollowUpComposerStaysAnExperienceAndSendsTheSeriesLinkOnce() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/posts/post-1"] = (experienceEnvelope(offered: true), 200)
        CannedFeedURLProtocol.handlers["/api/v1/posts"] = (experienceEnvelope(offered: false), 201)
        let loader = try ExperienceFollowUpModel(client: makeClient(), anchorId: "post-1")
        await loader.load()
        guard case let .ready(followUp) = loader.state else { return XCTFail("Expected a follow-up") }
        let viewModel = try NativePostComposeViewModel(client: makeClient(), followUp: followUp)
        XCTAssertEqual(viewModel.availablePostTypes, [.experience])
        XCTAssertEqual(viewModel.experienceTemplateKey, .creditCard)
        viewModel.title = "Second attempt"
        viewModel.bodyText = "Body"
        viewModel.experienceStructuredDataJSON = """
        {"topic_ids":["11111111-1111-4111-8111-111111111111"],"attempt":"apply","result":"approved",
        "application_date":"2026-03-01"}
        """
        viewModel.turnstileToken = "turnstile-token"
        viewModel.experienceTemplateKey = .bankAccount

        async let first: Void = viewModel.publish()
        async let second: Void = viewModel.publish()
        _ = await (first, second)

        let creates = zip(CannedFeedURLProtocol.capturedURLs, CannedFeedURLProtocol.capturedBodies)
            .filter { $0.0.path == "/api/v1/posts" }
        XCTAssertEqual(creates.count, 1)
        let body = try XCTUnwrap(creates.first?.1)
        XCTAssertTrue(body.contains(#""follow_up_to_post_id":"post-1""#))
        XCTAssertTrue(body.contains(#""subject_individual_id":"individual-1""#))
        XCTAssertTrue(body.contains(#""experience_template_key":"credit_card""#))
        XCTAssertEqual(viewModel.experienceTemplateKey, .creditCard)
    }
}

/// An experience post with every field the decoder requires, plus `extra` post fields.
func experienceEnvelope(offered: Bool, extra: String = "") -> Data {
    Data("""
    {"post":{"id":"post-1","post_type":"experience","title":"First","markdown":"Body",
    "created_by_id":"user-1","created_at":"2026-01-01T00:00:00Z","privacy":"public","is_anonymous":false,
    "root_post_id":null,"community_id":null,"deleted_at":null,"deleted_by_id":null,"locked_at":null,
    "locked_by_id":null,"archived_at":null,"archived_by_id":null,"clearance_reason":null,
    "clearance_updated_at":null,"updated_by_id":null,"experience_template_key":"credit_card",\(extra)
    "can_add_experience_follow_up":\(offered)},
    "experience_subject":{"individual_id":"individual-1"}}
    """.utf8)
}
