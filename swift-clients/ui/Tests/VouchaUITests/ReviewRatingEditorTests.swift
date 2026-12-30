import Foundation
import ViewInspector
@testable import VouchaAPI
import VouchaCore
@testable import VouchaFeatures
import VouchaLocalization
import VouchaModels
import XCTest

@MainActor
final class ReviewRatingEditorTests: NativeRouteSurfaceViewModelTestCase {
    func testAuthorSavesTwoChangesInOneRequestKeepingOriginalPositions() async throws {
        let client = try makeClient()
        CannedFeedURLProtocol.handlers["/api/v1/posts/two-topic-review"] = (
            ApiFixtureLoader.data("native.posts.author-review.ratings"), 200
        )
        let response: PostEnvelope = try await client.send(.post(idOrSlug: "two-topic-review"))
        let thread = NativeCommentThreadViewModel(
            client: client,
            rootPostId: "two-topic-review",
            currentUserId: "user-1"
        )
        thread.apply(detailResponse: response)
        let post = try XCTUnwrap(thread.rootPost)
        XCTAssertEqual(post.reviewTopicRatings?.map(\.rating), [4, 2])
        var mutation = post
        mutation.reviewTopicRatings = nil
        XCTAssertEqual(
            thread.mergedMutationPost(mutation, preserving: post).reviewTopicRatings,
            post.reviewTopicRatings
        )
        mutation.reviewTopicRatings = []
        XCTAssertEqual(thread.mergedMutationPost(mutation, preserving: post).reviewTopicRatings, [])
        XCTAssertNil(ReviewRatingEditor(client: client, post: post, viewer: nil))
        XCTAssertNil(ReviewRatingEditor(client: client, post: post, viewer: "another"))
        let editor = try XCTUnwrap(ReviewRatingEditor(client: client, post: post, viewer: post.createdById))
        let path = "/api/v1/posts/\(post.id)/ratings"
        CannedFeedURLProtocol.handlers[path] = (Data(), 204)
        let buttons = try editor.inspect().findAll(ViewType.Button.self)
        XCTAssertEqual(buttons.count, 11)
        try buttons[4].tap()
        try buttons[5].tap()
        XCTAssertEqual(editor.model.edits.count, 2)
        try editor.inspect().vStack().button(1).tap()
        let task = try XCTUnwrap(editor.model.saveTask)
        await task.value
        XCTAssertEqual(editor.model.message, .nativeSwiftCommonSaved)
        let requests = CannedFeedURLProtocol.capturedRequests.filter { $0.url.path == path }
        XCTAssertEqual(requests.map(\.method), ["PUT"])
        let body = try XCTUnwrap(requests.first?.body)
        let json = try XCTUnwrap(JSONSerialization.jsonObject(with: Data(body.utf8)) as? [String: [[String: Any]]])
        XCTAssertEqual(json["expected_ratings"]?.compactMap { $0["order_index"] as? Int }, [0, 2])
        XCTAssertEqual(json["expected_ratings"]?.compactMap { $0["rating"] as? Int }, [4, 2])
        XCTAssertEqual(json["ratings"]?.compactMap { $0["rating"] as? Int }, [5, 1])
        XCTAssertEqual(json["ratings"]?.compactMap { $0["order_index"] as? Int }, [0, 2])
        XCTAssertTrue(editor.model.edits.isEmpty)
    }
}
