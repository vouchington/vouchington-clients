import Foundation
import SwiftUI
import ViewInspector
@testable import VouchaAPI
@testable import VouchaFeatures
import VouchaModels
import VouchaTestSupport
import XCTest

@MainActor
final class ReviewExperienceEditTests: NativeRouteSurfaceViewModelTestCase {
    private let postId = "70000000-0000-7000-8000-000000005605"
    private var path: String {
        "/api/v1/posts/\(postId)"
    }

    private var detail: Data {
        ApiFixtureLoader.data("native.posts.review-editable-experiences")
    }

    private func thread(_ viewer: String? = "user-1", data: Data? = nil) throws -> NativeCommentThreadViewModel {
        let model = try NativeCommentThreadViewModel(client: makeClient(), rootPostId: postId, currentUserId: viewer)
        try model.apply(detailResponse: JSONDecoder.vouchaFixtureDecoder.decode(
            PostEnvelope.self,
            from: data ?? detail
        ))
        CannedFeedURLProtocol.requestHandlers["PATCH \(path)"] = (
            ApiFixtureLoader.data("native.posts.review-update-experiences"), 200
        )
        return model
    }

    private func changedDetail(_ change: (inout [String: Any]) throws -> Void) throws -> Data {
        var value = try XCTUnwrap(JSONSerialization.jsonObject(with: detail) as? [String: Any])
        try change(&value)
        return try JSONSerialization.data(withJSONObject: value)
    }

    private func patch() throws -> [String: Any] {
        let request = try XCTUnwrap(CannedFeedURLProtocol.capturedRequests.first { $0.method == "PATCH" })
        XCTAssertEqual(request.url.path, path)
        let data = try Data(XCTUnwrap(request.body).utf8)
        return try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
    }

    func testAuthorClearsEditableLinksInTheSheetAndRefreshesPublicLinks() async throws {
        let model = try thread()
        let composer = try model.editComposer(for: XCTUnwrap(model.rootPost))
        let picker = try XCTUnwrap(composer.reviewExperiences)
        XCTAssertEqual(picker.selected.map(\.title), ["Applied"])
        XCTAssertEqual(picker.choices.count, 1)
        let sheet = NativeCommentThreadComposerSheet(
            composer: composer, showingTurnstile: .constant(false), viewModel: model, turnstileSiteKey: nil,
            onSubmit: { _ in }, onCancel: {}, onCaptureTurnstile: { _ in }
        )
        let toggle = try sheet.inspect().find(ViewType.Toggle.self)
        XCTAssertEqual(try toggle.labelView().text().string(), "Applied")
        try toggle.tap()
        XCTAssertEqual(picker.submittedIds, [])
        XCTAssertEqual(picker.choices.map(\.title), ["Applied"])
        CannedFeedURLProtocol.handlers[path] = try (changedDetail {
            $0["review_editable_linked_experiences"] = []
            $0["review_linked_experiences"] = []
            $0["review_saved_experience_link_count"] = 1
        }, 200)

        await model.edit(postId: postId, markdown: composer.markdown, reviewExperiences: picker)

        let body = try patch()
        XCTAssertEqual(body["markdown"] as? String, "Here is how my application went.")
        XCTAssertEqual(body["review_experience_ids"] as? [String], [])
        XCTAssertTrue(model.reviewLinkedExperiences.isEmpty)
        XCTAssertEqual(model.reviewEdit?.saved, [])
        XCTAssertEqual(model.reviewEdit?.preservedCount, 1)
    }

    func testRestoringTheOriginalSelectionOmitsIdsFromBodyEdit() async throws {
        let model = try thread()
        let picker = try XCTUnwrap(model.editComposer(for: XCTUnwrap(model.rootPost)).reviewExperiences)
        let saved = try XCTUnwrap(picker.selected.first)
        picker.setSelected(saved, false)
        picker.setSelected(saved, true)

        await model.edit(postId: postId, markdown: "Updated", reviewExperiences: picker)

        XCTAssertNil(try patch()["review_experience_ids"])
        XCTAssertEqual(model.reviewLinkedExperiences.map(\.title), ["Applied"])
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 1)
    }

    func testOnlyAuthorWithEditableSidecarCanChooseLinks() throws {
        let missing = try changedDetail { $0["review_editable_linked_experiences"] = nil }
        let readOnly = try changedDetail { $0["community_review_state"] = "community_removed" }
        for model in try [thread("staff"), thread(nil), thread(data: missing), thread(data: readOnly)] {
            XCTAssertNil(try model.editComposer(for: XCTUnwrap(model.rootPost)).reviewExperiences)
        }
    }

    func testPreservedLinksReserveSpaceAndOnlyEditableSelectionIsSent() async throws {
        let model = try thread()
        let picker = try XCTUnwrap(model.editComposer(for: XCTUnwrap(model.rootPost)).reviewExperiences)
        picker.linkLimit = 2
        CannedFeedURLProtocol.handlers["/api/v1/posts"] = (ApiFixtureLoader.data("native.topics.experiences.list"), 200)
        await picker.loadMore()
        let candidate = try XCTUnwrap(picker.choices.last)
        XCTAssertFalse(picker.canChange(candidate.id))
        try picker.setSelected(XCTUnwrap(picker.selected.first), false)
        picker.setSelected(candidate, true)
        CannedFeedURLProtocol.handlers[path] = (Data(), 500)

        await model.edit(postId: postId, markdown: "Updated", reviewExperiences: picker)

        XCTAssertEqual(try patch()["review_experience_ids"] as? [String], [candidate.id])
        XCTAssertNil(model.reviewEdit)
        XCTAssertTrue(model.reviewLinkedExperiences.isEmpty)
    }

    func testAnonymousReviewAddsOnlyAnonymousCandidates() async throws {
        let data = try changedDetail {
            var post = try XCTUnwrap($0["post"] as? [String: Any])
            post["is_anonymous"] = true
            $0["post"] = post
        }
        let model = try thread(data: data)
        let picker = try XCTUnwrap(model.editComposer(for: XCTUnwrap(model.rootPost)).reviewExperiences)
        picker.linkLimit = 3
        var page = try XCTUnwrap(JSONSerialization.jsonObject(
            with: ApiFixtureLoader.data("native.topics.experiences.list")
        ) as? [String: Any])
        var posts = try XCTUnwrap(page["posts"] as? [String: [String: Any]])
        let candidate = try XCTUnwrap(posts.keys.sorted().first)
        posts[candidate]?["is_anonymous"] = true
        page["posts"] = posts
        CannedFeedURLProtocol.handlers["/api/v1/posts"] = try (JSONSerialization.data(withJSONObject: page), 200)

        await picker.loadMore()

        XCTAssertEqual(picker.choices.map(\.id), picker.selected.map(\.id) + [candidate])
    }

    func testAccountChangeWhileSavingPreventsCommitOrFollowUpRead() async throws {
        let model = try thread()
        let composer = try model.editComposer(for: XCTUnwrap(model.rootPost))
        let picker = try XCTUnwrap(composer.reviewExperiences)
        try picker.setSelected(XCTUnwrap(picker.selected.first), false)
        CannedFeedURLProtocol.suspendResponse(path: path)
        let save = Task { await model.edit(postId: postId, markdown: composer.markdown, reviewExperiences: picker) }
        let pending = await CannedFeedURLProtocol.waitForSuspendedResponse(path: path)
        XCTAssertTrue(pending)
        model.invalidateSession()
        CannedFeedURLProtocol.releaseResponse(path: path)
        await save.value

        XCTAssertNil(model.rootPost)
        XCTAssertNil(model.reviewEdit)
        XCTAssertTrue(model.reviewLinkedExperiences.isEmpty)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 1)
    }

    func testSessionAndDetailReplacementsFenceStaleSelections() async throws {
        let model = try thread()
        let composer = try model.editComposer(for: XCTUnwrap(model.rootPost))
        let picker = try XCTUnwrap(composer.reviewExperiences)
        try picker.setSelected(XCTUnwrap(picker.selected.first), false)
        try model.apply(detailResponse: JSONDecoder.vouchaFixtureDecoder.decode(PostEnvelope.self, from: detail))
        await model.edit(postId: postId, markdown: composer.markdown, reviewExperiences: picker)

        let current = try XCTUnwrap(model.editComposer(for: XCTUnwrap(model.rootPost)).reviewExperiences)
        model.client?.fenceSessionRequests()
        await current.loadMore()
        await model.edit(postId: postId, markdown: composer.markdown, reviewExperiences: current)
        XCTAssertFalse(current.isAvailable)
        XCTAssertTrue(CannedFeedURLProtocol.capturedRequests.isEmpty)
    }
}
