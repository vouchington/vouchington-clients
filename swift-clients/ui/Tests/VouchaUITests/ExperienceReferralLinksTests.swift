import Foundation
import ViewInspector
import VouchaAPI
@testable import VouchaFeatures
import VouchaModels
import VouchaTestSupport
import XCTest

@MainActor
final class ExperienceReferralLinksTests: NativeRouteSurfaceViewModelTestCase {
    private let path = "/api/v1/topics/referral-program-1/prioritized-referral-links"

    func testThreadLoadsPersonalizedLinksForTheHydratedRoot() async throws {
        let client = try makeClient()
        let detail = try JSONDecoder.vouchaFixtureDecoder.decode(
            PostEnvelope.self, from: ApiFixtureLoader.data("native.posts.experience-referral")
        )
        let surface = NativeCommentThreadSurface(client: client, routeMatch: nil, isSignedIn: false, showSignIn: {})
        surface.viewModel.apply(detailResponse: detail)
        CannedFeedURLProtocol.handlers[path] = (ApiFixtureLoader.data("web.referral-links.prioritized.default"), 200)
        let view = try surface.inspect().find(ExperienceReferralLinks.self).actualView()
        XCTAssertThrowsError(try view.inspect().find(ViewType.Link.self))

        try await view.inspect().vStack().callTask()

        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 1)
        XCTAssertNil(CannedFeedURLProtocol.capturedURLs.last?.query)
        XCTAssertEqual(try view.inspect().find(ViewType.Link.self).labelView().text().string(), "My test card link")
        XCTAssertEqual(
            try view.inspect().find(ViewType.Link.self).url().absoluteString,
            "https://example.com/apply/test-card"
        )

        for state in [CommunityReviewState.communityRejected, .communityRemoved] {
            surface.viewModel.communityReviewState = state
            XCTAssertThrowsError(try surface.inspect().find(ExperienceReferralLinks.self))
        }
        surface.viewModel.communityReviewState = nil
        surface.viewModel.rootPost?.experienceReferralTopics = nil
        XCTAssertThrowsError(try surface.inspect().find(ExperienceReferralLinks.self))
    }

    func testSkipsUnsafeAndUnrelatedLinksAndKeepsServerOrder() async throws {
        var payload = try XCTUnwrap(JSONSerialization.jsonObject(
            with: ApiFixtureLoader.data("web.referral-links.prioritized.default")
        ) as? [String: Any])
        let first = try XCTUnwrap((payload["links"] as? [[String: Any]])?.first)
        var unsafe = first
        unsafe["url"] = "file:///tmp/link"
        var unrelated = first
        unrelated["referral_program_id"] = "another"
        var last = first
        last["id"] = "second"
        last["label"] = NSNull()
        payload["links"] = [first, unsafe, unrelated, last]
        CannedFeedURLProtocol.handlers[path] = try (JSONSerialization.data(withJSONObject: payload), 200)
        let model = ExperienceReferralLinksModel()

        try await model.load(client: makeClient(), programId: "referral-program-1")

        XCTAssertEqual(model.links.map(\.id), ["referral-link-1", "second"])
        XCTAssertEqual(model.links.last?.label, "https://example.com/apply/test-card")
    }

    func testUnavailableLinksLeaveThePostWithoutAReferralSection() async throws {
        CannedFeedURLProtocol.handlers[path] = (Data("{}".utf8), 500)
        let view = try ExperienceReferralLinks(client: makeClient(), programId: "referral-program-1")
        try await view.inspect().vStack().callTask()
        XCTAssertThrowsError(try view.inspect().find(ViewType.Text.self))
    }
}
