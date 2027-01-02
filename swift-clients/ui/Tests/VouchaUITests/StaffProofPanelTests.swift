import CoreGraphics
import Foundation
import ViewInspector
import VouchaAPI
@testable import VouchaFeatures
import VouchaLocalization
import VouchaModels
import VouchaTestSupport
import XCTest

@MainActor
final class StaffProofPanelTests: NativeRouteSurfaceViewModelTestCase {
    private let postId = "70000000-0000-7000-8000-000000005543"
    private let token = "70000000-0000-7000-8000-000000005544"
    private var path: String {
        "/api/v1/posts/\(postId)/proof"
    }

    private var status: Data {
        ApiFixtureLoader.data("native.posts.staff-proof.review")
    }

    private func thread() throws -> NativeCommentThreadViewModel {
        let thread = try NativeCommentThreadViewModel(
            client: makeClient(), rootPostId: postId, currentUserId: "admin", isSignedIn: true
        )
        var post = Post(
            id: postId, slug: nil, postType: .review, title: nil, markdown: "Body", html: nil,
            parentId: nil, rootId: postId, createdById: "author", createdAt: .now, broadcast: .everyone,
            privacy: .public, isAnonymous: false, communityId: nil, clearanceStatus: nil
        )
        let decoder = JSONDecoder()
        decoder.keyDecodingStrategy = .convertFromSnakeCase
        post.reviewTopicRatings = try decoder.decode([ReviewRating].self, from: Data("""
        [
          {"topic_id":"70000000-0000-7000-8000-000000005546","topic":{"name":"One"},"rating":5,"order_index":0},
          {"topic_id":"70000000-0000-7000-8000-000000005545","topic":{"name":"Two"},"rating":3,"order_index":1}
        ]
        """.utf8))
        thread.rootPost = post
        return thread
    }

    private func model(_ thread: NativeCommentThreadViewModel) throws -> StaffProofModel {
        let viewer = try PostReadViewer(id: "admin", epoch: XCTUnwrap(thread.threadEpoch))
        let target = try XCTUnwrap(StaffProofTarget(thread: thread, admin: true, viewer: viewer))
        CannedFeedURLProtocol.handlers[path] = (status, 200)
        CannedFeedURLProtocol.handlers[path + "/file"] = (Data("%PDF-file".utf8), 200)
        CannedFeedURLProtocol.contentTypes[path + "/file"] = "application/octet-stream"
        CannedFeedURLProtocol.setResponseHeaders(
            ["Content-Type": "application/octet-stream", "X-Proof-Id": token], path: path + "/file"
        )
        return StaffProofModel(thread: thread, target: target)
    }

    func testReviewRequiresCurrentUnsuspendedAdministrator() throws {
        let thread = try thread()
        let viewer = try PostReadViewer(id: "admin", epoch: XCTUnwrap(thread.threadEpoch))
        XCTAssertNil(StaffProofTarget(thread: thread, admin: false, viewer: viewer))
        XCTAssertNil(StaffProofTarget(thread: thread, admin: true, viewer: nil))
        XCTAssertNil(StaffProofTarget(thread: thread, admin: true, viewer: .init(id: "other", epoch: viewer.epoch)))
        thread.communityReviewState = .communityRemoved
        XCTAssertNil(StaffProofTarget(thread: thread, admin: true, viewer: viewer))
        thread.communityReviewState = nil
        thread.invalidateSession()
        XCTAssertNil(StaffProofTarget(thread: thread, admin: true, viewer: viewer))
    }

    private func twoPages() throws -> Data {
        let bytes = NSMutableData()
        let consumer = try XCTUnwrap(CGDataConsumer(data: bytes))
        var bounds = CGRect(x: 0, y: 0, width: 612, height: 792)
        let context = try XCTUnwrap(CGContext(consumer: consumer, mediaBox: &bounds, nil))
        for gray in [CGFloat(0), CGFloat(0.5)] {
            context.beginPDFPage(nil)
            context.setFillColor(gray: gray, alpha: 1)
            context.fill(bounds)
            context.endPDFPage()
        }
        context.closePDF()
        return bytes as Data
    }

    func testExperienceShowsClaimsAndWithholdsVerificationForUnsupportedFields() async throws {
        let thread = try thread()
        let decoder = JSONDecoder()
        decoder.keyDecodingStrategy = .convertFromSnakeCase
        thread.rootPost?.structuredData = try decoder.decode(ExperienceDetails.self, from: Data("""
        {"topic_ids":["70000000-0000-7000-8000-000000005614"], "currency":"usd", "bonus_requirements":"Pay <twice>",
         "credit_limit":{"amount":500,"currency":"usd"}, "application_method":"online",
         "cards_opened_24m":2, "existing_relationship":true,
         "stated_income_range":{"minimum":{"amount":100,"currency":"usd"},"maximum":null}}
        """.utf8))
        let review = try model(thread)
        let topicPath = "/api/v1/topics/70000000-0000-7000-8000-000000005614"
        let fixture = String(decoding: ApiFixtureLoader.data("web.topics.show.default"), as: UTF8.self)
        let topic = fixture.replacingOccurrences(of: "topic-1", with: "70000000-0000-7000-8000-000000005614")
        CannedFeedURLProtocol.handlers[topicPath] = (Data(topic.utf8), 200)
        await review.load()
        let panel = StaffProofPanel(model: review)
        _ = try panel.inspect().find(text: "Pay <twice>")
        _ = try panel.inspect().find(text: "5 USD")
        _ = try panel.inspect().find(text: "Test Topic")
        XCTAssertEqual(review.experience?.count, 8)
        XCTAssertTrue(review.mayVerify)
        for response in [fixture, topic.replacingOccurrences(of: "Test Topic", with: " ")] {
            CannedFeedURLProtocol.handlers[topicPath] = (Data(response.utf8), 200)
            await review.load()
            XCTAssertEqual(review.failure, .sharedProofLoadFailed)
            XCTAssertNil(review.experience)
            XCTAssertFalse(review.mayVerify)
        }
        CannedFeedURLProtocol.handlers[topicPath] = (Data(), 404)
        await review.load()
        XCTAssertNotNil(review.failure)
        XCTAssertFalse(review.mayVerify)
        thread.rootPost?.structuredData = try decoder.decode(ExperienceDetails.self, from: Data("""
        {"unknown_claim":true}
        """.utf8))
        let unknown = try model(thread)
        await unknown.load()
        XCTAssertNil(unknown.experience)
        XCTAssertFalse(unknown.mayVerify)
    }

    func testExperienceProofShowsComposerChoicesInTheReviewLocale() throws {
        let thread = try thread()
        let decoder = JSONDecoder()
        decoder.keyDecodingStrategy = .convertFromSnakeCase
        let locale = Locale(identifier: "fr")
        var post = try XCTUnwrap(thread.rootPost)
        for field in [ExperienceField.applicationMethod, .accountType, .creditScoreRange, .occurredPrecision] {
            XCTAssertFalse(field.options.isEmpty)
            for (raw, key) in field.options {
                let data = try JSONEncoder().encode([field.rawValue: raw])
                post.structuredData = try decoder.decode(ExperienceDetails.self, from: data)
                let row = try XCTUnwrap(StaffProofExperience.rows(post, topicNames: [:])?.first)
                XCTAssertEqual(row.label, field.label)
                XCTAssertEqual(row.value.display(locale: locale), UiMessages.string(key, locale: locale))
            }
        }
    }

    func testLetterPDFContentFillsTheLongEdge() throws {
        let image = try StaffProofPreview(data: twoPages()).image
        XCTAssertEqual(image.height, 1_600)
        XCTAssertEqual(image.width, 1_236)
        let pixels = try XCTUnwrap(image.dataProvider?.data)
        let bytes = try XCTUnwrap(CFDataGetBytePtr(pixels))
        for row in [4, image.height - 5] {
            XCTAssertLessThan(bytes[row * image.bytesPerRow + image.width * 2], 16)
        }
    }

    func testVerifiedWriteWithFailedStatusReadShowsLoadFailure() async throws {
        let model = try model(thread())
        await model.load()
        await model.download { _ in }
        XCTAssertTrue(model.canVerify)
        CannedFeedURLProtocol.queuedHandlers[path] = [(status, 200, 0), (Data(), 503, 0)]
        CannedFeedURLProtocol.requestHandlers["POST " + path + "/verify"] = (Data(), 204)
        await model.verify()
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods.filter { $0 == "POST" }.count, 1)
        XCTAssertEqual(model.failure, .sharedProofLoadFailed)
        XCTAssertFalse(model.canVerify)
    }

    func testOnlySavedReviewWithMatchingRatingsCanSubmit() async throws {
        let thread = try thread()
        let model = try model(thread)
        let panel = StaffProofPanel(model: model)
        await model.load()
        _ = try panel.inspect().find(text: "One")
        _ = try panel.inspect().find(text: "Rating: 5")
        _ = try panel.inspect().find(text: "Two")
        _ = try panel.inspect().find(text: "Rating: 3")
        _ = try panel.inspect().find(button: "Preview")
        XCTAssertThrowsError(try panel.inspect().find(button: "Download proof"))
        XCTAssertTrue(try panel.inspect().find(button: "Verify proof").isDisabled())
        await model.verify()
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["GET"])
        CannedFeedURLProtocol.handlers[path + "/file"] = try (twoPages(), 200)
        await model.openPreview()
        let preview = try XCTUnwrap(model.preview)
        XCTAssertEqual(preview.count, 2)
        model.selectPage(2)
        XCTAssertEqual(preview.page, 2)
        _ = try panel.inspect().find(ViewType.Image.self)
        XCTAssertFalse(try panel.inspect().find(button: "Verify proof").isDisabled())
        CannedFeedURLProtocol.requestHandlers["POST " + path + "/verify"] = (Data(), 204)
        await model.verify()
        let post = try XCTUnwrap(CannedFeedURLProtocol.capturedMethods.firstIndex(of: "POST"))
        XCTAssertEqual(CannedFeedURLProtocol.capturedBodies[post], "{\"proofId\":\"\(token)\"}")
        XCTAssertFalse(model.canVerify)
    }

    func testChangedFactsRequireRefreshingDetailsAndReplacementInvalidatesSave() async throws {
        let thread = try thread()
        let first = try model(thread)
        await first.load()
        await first.download { _ in }
        XCTAssertTrue(first.canVerify)
        let replaced = String(decoding: status, as: UTF8.self).replacingOccurrences(of: token, with: UUID().uuidString)
        CannedFeedURLProtocol.handlers[path] = (Data(replaced.utf8), 200)
        await first.verify()
        XCTAssertFalse(first.canVerify)
        thread.rootPost?.reviewTopicRatings = []
        XCTAssertNil(first.token)
        let changed = try model(thread)
        await changed.load()
        let panel = StaffProofPanel(model: changed)
        _ = try panel.inspect().find(button: "Refresh post details before verifying")
        XCTAssertTrue(try panel.inspect().find(button: "Verify proof").isDisabled())
        XCTAssertFalse(CannedFeedURLProtocol.capturedMethods.contains("POST"))
    }

    func testCorruptPreviewCannotEnableVerification() async throws {
        let model = try model(thread())
        await model.load()
        await model.openPreview()
        XCTAssertNil(model.preview)
        XCTAssertFalse(model.canVerify)
        XCTAssertNotNil(model.failure)
    }

    func testSessionLossDuringTopicLookupStopsReviewBeforeNextTopic() async throws {
        let thread = try thread()
        let first = "70000000-0000-7000-8000-000000005614"
        let second = "70000000-0000-7000-8000-000000005615"
        let decoder = JSONDecoder()
        decoder.keyDecodingStrategy = .convertFromSnakeCase
        let details = try JSONEncoder().encode(["topic_ids": [first, second]])
        thread.rootPost?.structuredData = try decoder.decode(ExperienceDetails.self, from: details)
        let review = try model(thread)
        let firstPath = "/api/v1/topics/\(first)"
        let fixture = String(decoding: ApiFixtureLoader.data("web.topics.show.default"), as: UTF8.self)
        let topic = fixture.replacingOccurrences(of: "topic-1", with: first)
        CannedFeedURLProtocol.handlers[firstPath] = (Data(topic.utf8), 200)
        CannedFeedURLProtocol.suspendResponse(path: firstPath)
        let task = Task { await review.load() }
        let held = await CannedFeedURLProtocol.waitForSuspendedResponse(path: firstPath)
        XCTAssertTrue(held)
        thread.invalidateSession()
        CannedFeedURLProtocol.releaseResponse(path: firstPath)
        await task.value

        XCTAssertNil(review.experience)
        XCTAssertFalse(review.mayVerify)
        await review.verify()
        XCTAssertFalse(CannedFeedURLProtocol.capturedURLs.map(\.path).contains("/api/v1/topics/\(second)"))
        XCTAssertFalse(CannedFeedURLProtocol.capturedMethods.contains("POST"))
    }

    func testLossOfViewerDuringDownloadPreventsWritingBytes() async throws {
        let thread = try thread()
        let model = try model(thread)
        await model.load()
        CannedFeedURLProtocol.suspendResponse(path: path + "/file")
        let task = Task { await model.download { _ in XCTFail("Must not save after exit") } }
        let held = await CannedFeedURLProtocol.waitForSuspendedResponse(path: path + "/file")
        XCTAssertTrue(held)
        thread.invalidateSession()
        model.close()
        CannedFeedURLProtocol.releaseResponse(path: path + "/file")
        await task.value
        XCTAssertNil(model.status)
        XCTAssertFalse(model.canVerify)
    }
}
