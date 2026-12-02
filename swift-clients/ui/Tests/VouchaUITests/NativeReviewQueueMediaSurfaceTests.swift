import Foundation
import SwiftUI
import ViewInspector
import VouchaAPI
import VouchaCore
import VouchaDesignSystem
@testable import VouchaFeatures
import VouchaModels
import VouchaTestSupport
import XCTest

@MainActor
final class NativeReviewQueueMediaSurfaceTests: NativeRouteSurfaceViewModelTestCase {
    func testSensitiveMediaIsConcealedUntilRevealThenRendersWholeGroup() throws {
        let viewModel = try makeViewModel(posts: [decodedPost(id: "sensitive", requiresReveal: true)])
        viewModel.exposureState = try decodedExposure(inCooldown: false)
        viewModel.exposureIsStale = false

        var inspection = try NativeReviewQueueSurface(viewModel: viewModel).inspect()

        XCTAssertNoThrow(try inspection.find(text: "Sensitive media is hidden."))
        XCTAssertNoThrow(try inspection.find(button: "Reveal"))
        XCTAssertTrue(inspection.findAll(ViewType.View<AsyncImageView>.self).isEmpty)

        viewModel.revealedPostIds.insert("sensitive")
        inspection = try NativeReviewQueueSurface(viewModel: viewModel).inspect()

        let images = inspection.findAll(ViewType.View<AsyncImageView>.self)
        XCTAssertEqual(images.count, 2)
        XCTAssertEqual(
            try images[0].actualView().resolvedURLString,
            "https://images.voucha.ai/images/placements/placement-1/0/image-1?w=960"
        )
        XCTAssertEqual(
            try images[1].actualView().resolvedURLString,
            "https://images.voucha.ai/images/placements/placement-2/0/image-2?w=960"
        )
        XCTAssertNoThrow(try inspection.find(text: "First image"))
        XCTAssertNoThrow(try inspection.find(text: "Second image"))
    }

    func testNonSensitiveMediaRendersWhileSensitiveRevealIsGated() throws {
        let posts = try [
            decodedPost(id: "sensitive", requiresReveal: true),
            decodedPost(id: "safe", requiresReveal: false)
        ]
        let viewModel = try makeViewModel(posts: posts)
        viewModel.exposureIsStale = true

        let inspection = try NativeReviewQueueSurface(viewModel: viewModel).inspect()

        XCTAssertEqual(inspection.findAll(ViewType.View<AsyncImageView>.self).count, 2)
        XCTAssertTrue(try inspection.find(button: "Reveal").isDisabled())
        XCTAssertNoThrow(try inspection.find(text: "Exposure status needs an update."))
    }

    func testSeparatePlacementsOfSameImageKeepTheirOwnMediaRows() throws {
        let post = try decodedPost(id: "shared-image", requiresReveal: false, repeatedImageId: true)
        let viewModel = try makeViewModel(posts: [post])
        let inspection = try NativeReviewQueueSurface(viewModel: viewModel).inspect()

        let images = inspection.findAll(ViewType.View<AsyncImageView>.self)
        XCTAssertEqual(images.count, 2)
        XCTAssertEqual(
            try images[0].actualView().resolvedURLString,
            "https://images.voucha.ai/images/placements/placement-1/0/image-1?w=960"
        )
        XCTAssertEqual(
            try images[1].actualView().resolvedURLString,
            "https://images.voucha.ai/images/placements/placement-2/0/image-1?w=960"
        )
        XCTAssertNoThrow(try inspection.find(text: "First image"))
        XCTAssertNoThrow(try inspection.find(text: "Second image"))
    }

    func testCooldownAndStaleStatesOfferBreakAndRefetchWithoutDisablingActions() throws {
        let post = try decodedPost(id: "sensitive", requiresReveal: true)
        let viewModel = try makeViewModel(posts: [post])
        viewModel.exposureState = try decodedExposure(inCooldown: true)
        viewModel.exposureIsStale = false

        var inspection = try NativeReviewQueueSurface(viewModel: viewModel).inspect()

        XCTAssertNoThrow(try inspection.find(text: "Take a short break before revealing more sensitive media."))
        XCTAssertNoThrow(try inspection.find(button: "Check again"))
        XCTAssertFalse(try inspection.find(button: "Approve").isDisabled())
        XCTAssertFalse(try inspection.find(button: "Reject").isDisabled())

        viewModel.exposureIsStale = true
        inspection = try NativeReviewQueueSurface(viewModel: viewModel).inspect()
        XCTAssertNoThrow(try inspection.find(text: "Exposure status needs an update."))
        XCTAssertNoThrow(try inspection.find(button: "Check exposure"))
        XCTAssertFalse(try inspection.find(button: "Approve").isDisabled())
    }

    func testExposureCountRendersOnlyDuringFreshCooldown() async throws {
        let exposurePath = "/api/v1/moderation/exposure"
        let post = try decodedPost(id: "sensitive", requiresReveal: true)
        let viewModel = try makeViewModel(posts: [post])
        defer { viewModel.cancelScheduledCooldownRefetch() }
        let active = """
        {"exposure":{"count":7,"count_capped":false,"threshold":10,"in_cooldown":false,"cooldown_ends_at":null}}
        """
        let cooldownEnd = ISO8601DateFormatter().string(from: Date().addingTimeInterval(300))
        let exact = """
        {"exposure":{"count":10,"count_capped":false,"threshold":10,"in_cooldown":true,
        "cooldown_ends_at":"\(cooldownEnd)"}}
        """
        let capped = """
        {"exposure":{"count":83,"count_capped":true,"threshold":10,"in_cooldown":true,
        "cooldown_ends_at":"\(cooldownEnd)"}}
        """
        CannedFeedURLProtocol.queuedHandlers[exposurePath] = [
            (Data(active.utf8), 200, 0),
            (Data(exact.utf8), 200, 0),
            (Data(capped.utf8), 200, 0),
            (Data(), 500, 0)
        ]
        let surface = NativeReviewQueueSurface(viewModel: viewModel)
            .environment(\.locale, Locale(identifier: "en"))

        await viewModel.refetchExposure()
        XCTAssertThrowsError(try surface.inspect().find(text: "Sensitive items revealed this hour: 7"))
        XCTAssertFalse(try surface.inspect().find(button: "Reveal").isDisabled())

        await viewModel.refetchExposure()
        XCTAssertNoThrow(try surface.inspect().find(text: "Sensitive items revealed this hour: 10"))

        await viewModel.refetchExposure()
        XCTAssertNoThrow(try surface.inspect().find(text: "Sensitive items revealed this hour: 83+"))
        XCTAssertTrue(try surface.inspect().find(button: "Reveal").isDisabled())

        await viewModel.refetchExposure()
        XCTAssertThrowsError(try surface.inspect().find(text: "Sensitive items revealed this hour: 83+"))
    }

    func testCanonicalRevealedMediaUsesTheActiveClientsImageHost() throws {
        let response = try JSONDecoder.vouchaFixtureDecoder.decode(
            AdminReviewQueueResponse.self,
            from: ApiFixtureLoader.data("native.moderation.review-queue.default")
        )
        let post = try XCTUnwrap(response.results.first { !$0.mediaReveal.images.isEmpty })
        let config = try AppConfig(
            baseURL: XCTUnwrap(URL(string: "http://localhost:2999")),
            imageBaseURL: XCTUnwrap(URL(string: "https://review.images.test"))
        )
        let client = APIClient(
            config: config,
            cookieStorage: HTTPCookieStorage(),
            protocolClasses: [CannedFeedURLProtocol.self]
        )
        let viewModel = NativeReviewQueueViewModel(client: client, isSignedIn: true, isAdministrator: true)
        viewModel.items = [NativeReviewQueueItem(post: post, clearanceStatus: post.clearanceStatus)]
        viewModel.state = .loaded
        var rendered = try NativeReviewQueueSurface(viewModel: viewModel).inspect()
        XCTAssertTrue(rendered.findAll(ViewType.View<AsyncImageView>.self).isEmpty)
        XCTAssertNoThrow(try rendered.find(text: "Sensitive media is hidden."))

        viewModel.revealedPostIds.insert(post.id)
        rendered = try NativeReviewQueueSurface(viewModel: viewModel).inspect()
        let image = try rendered.find(ViewType.View<AsyncImageView>.self).actualView()
        XCTAssertEqual(
            image.resolvedURLString,
            "https://review.images.test/images/placements/019e82f2-a2c0-7000-8000-000000000002/1/019e82f2-a2c0-7000-8000-000000000001?w=960"
        )
        XCTAssertNoThrow(try rendered.find(text: "Flagged attachment"))
    }

    private func makeViewModel(posts: [AdminReviewQueuePost]) throws -> NativeReviewQueueViewModel {
        let viewModel = try NativeReviewQueueViewModel(
            client: makeClient(),
            isSignedIn: true,
            isAdministrator: true
        )
        viewModel.items = posts.map {
            NativeReviewQueueItem(post: $0, clearanceStatus: $0.clearanceStatus)
        }
        viewModel.state = .loaded
        return viewModel
    }

    private func decodedPost(
        id: String, requiresReveal: Bool, repeatedImageId: Bool = false
    ) throws -> AdminReviewQueuePost {
        let secondImageId = repeatedImageId ? "image-1" : "image-2"
        let data = Data(
            """
            {
              "id":"\(id)","title":"Title",
              "post_label":"Post","declared_language":null,"lingua_rs_detected_language":null,"slug":"\(
                  id
              )","markdown_preview":"Preview",
              "post_type":"discussion","created_by_id":"author",
              "created_at":"2026-06-01T11:30:00.000Z","root_post_id":null,"root_post_type":null,
              "root_slug":null,"clearance_status":"rejected","clearance_updated_at":null,
              "moderation_summary":{"disposition":"review","evidence_summary":{"flagged_category_count":1,"signal_count":2},"reason_codes":["provider_flagged"]},
              "media_reveal":{
                "requires_reveal":\(requiresReveal),
                "images":[
                  {"image_id":"image-1","placement_id":"placement-1","placement_revision":0,"order_index":0,"caption":"First image"},
                  {"image_id":"\(
                      secondImageId
                  )","placement_id":"placement-2","placement_revision":0,"order_index":1,"caption":"Second image"}
                ]
              }
            }
            """.utf8
        )
        return try JSONDecoder.vouchaFixtureDecoder.decode(AdminReviewQueuePost.self, from: data)
    }

    private func decodedExposure(inCooldown: Bool) throws -> ModerationExposureState {
        let data = Data(
            #"{"count":1,"count_capped":false,"threshold":10,"in_cooldown":\#(inCooldown),"cooldown_ends_at":"2099-07-29T20:00:00.000Z"}"#
                .utf8
        )
        return try JSONDecoder.vouchaFixtureDecoder.decode(ModerationExposureState.self, from: data)
    }
}
