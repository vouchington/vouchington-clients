import Foundation
import ViewInspector
import VouchaAPI
@testable import VouchaFeatures
import VouchaLocalization
import VouchaModels
import XCTest

@MainActor
final class OpenedPostBookmarkTests: NativeRouteSurfaceViewModelTestCase {
    private let id = "70000000-0000-7000-8000-000000005541"
    private var path: String {
        "/api/v1/bookmarks/post/\(id)/read"
    }

    private func thread(viewer: String? = "reader") throws -> NativeCommentThreadViewModel {
        let view = try NativeCommentThreadSurface(
            client: makeClient(), routeMatch: nil, currentUserId: viewer, isSignedIn: viewer != nil,
            showSignIn: {}
        )
        view.viewModel.rootPost = Post(
            id: id, slug: "some-post", postType: .discussion, title: nil, markdown: "Body", html: nil,
            parentId: nil, rootId: id, createdById: "author", createdAt: .now, broadcast: .everyone,
            privacy: .public, isAnonymous: false, communityId: nil, clearanceStatus: nil
        )
        _ = try view.inspect().find(OpenedPostBookmark.self)
        return view.viewModel
    }

    private func viewer(_ model: NativeCommentThreadViewModel) throws -> PostReadViewer {
        try PostReadViewer(id: "reader", epoch: XCTUnwrap(model.threadEpoch))
    }

    func testOpenedOnceThenExplicitUnreadSurvivesBookmarkRefresh() async throws {
        let model = try thread()
        let target = try XCTUnwrap(model.readTarget(viewer(model)))
        model.bookmarksByPostId[id] = ["save": true, "view": true]
        CannedFeedURLProtocol.requestHandlers["PUT " + path] = (Data(#"{"bookmark":{}}"#.utf8), 200)
        CannedFeedURLProtocol.requestHandlers["DELETE " + path] = (Data(), 204)
        await model.opened(target)
        XCTAssertTrue(model.readBookmark.read)
        let control = OpenedPostBookmark(viewer: target.viewer, thread: model)
        _ = try control.inspect().find(button: "Mark unread")
        await model.opened(target)
        await model.setPostRead(false, target: target)
        model.bookmarksByPostId[id]?["read"] = true
        await model.opened(target)
        XCTAssertFalse(model.readBookmark.read)
        XCTAssertTrue(model.readBookmark.manuallyUnread)
        XCTAssertThrowsError(try control.inspect().find(button: "Mark unread"))
        XCTAssertNil(model.readBookmark.failure)
        XCTAssertEqual(model.bookmarksByPostId[id]?["save"], true)
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["PUT", "DELETE"])
        XCTAssertEqual(CannedFeedURLProtocol.capturedRequests.map(\.expectedViewer), ["reader", "reader"])
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.map(\.path), [path, path])
    }

    func testExistingReadSkipsPutAndRefusalPreservesUnreadAction() async throws {
        let model = try thread()
        let target = try XCTUnwrap(model.readTarget(viewer(model)))
        model.bookmarksByPostId[id] = ["read": true]
        CannedFeedURLProtocol.requestHandlers["DELETE " + path] = (Data(), 409)
        await model.opened(target)
        await model.setPostRead(false, target: target)
        XCTAssertTrue(model.readBookmark.read)
        XCTAssertEqual(model.readBookmark.failure, .nativeCommonSomethingWentWrong)
        XCTAssertFalse(model.readBookmark.pending)
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["DELETE"])
    }

    func testThrottledReadAndStaffRefusalUseLocalizedCopyWithoutServerText() async throws {
        let model = try thread()
        let target = try XCTUnwrap(model.readTarget(viewer(model)))
        let failure = Data(#"{"error":{"code":"STAFF_MFA_REQUIRED","message":"private detail"}}"#.utf8)
        CannedFeedURLProtocol.requestHandlers["PUT " + path] = (failure, 429)
        await model.opened(target)
        XCTAssertFalse(model.readBookmark.read)
        let control = OpenedPostBookmark(viewer: target.viewer, thread: model)
        _ = try control.inspect().find(text: "Too many requests. Please try again later.")
        CannedFeedURLProtocol.requestHandlers["PUT " + path] = (Data("{}".utf8), 200)
        await model.setPostRead(true, target: target)
        XCTAssertNil(model.readBookmark.failure)
        CannedFeedURLProtocol.requestHandlers["DELETE " + path] = (failure, 403)
        await model.setPostRead(false, target: target)
        XCTAssertTrue(model.readBookmark.read)
        XCTAssertEqual(model.readBookmark.failure, .sharedStaffMfaBannerBody)
        CannedFeedURLProtocol.requestHandlers["DELETE " + path] = (failure, 503)
        await model.setPostRead(false, target: target)
        XCTAssertEqual(model.readBookmark.failure, .nativeCommonSomethingWentWrong)
    }

    func testNoWritesForMissingViewerMismatchedEpochOrUnpublishedPost() throws {
        let model = try thread()
        let reader = try viewer(model)
        XCTAssertNil(model.readTarget(nil))
        XCTAssertNil(model.readTarget(.init(id: "other", epoch: reader.epoch)))
        XCTAssertNil(model.readTarget(.init(id: reader.id, epoch: reader.epoch + 1)))
        model.communityReviewState = .automodHeld
        XCTAssertNil(model.readTarget(reader))
        model.communityReviewState = nil
        model.rootPost = nil
        XCTAssertNil(model.readTarget(reader))
        XCTAssertTrue(CannedFeedURLProtocol.capturedMethods.isEmpty)
    }

    func testPendingWriteCannotOverlapOrPublishAfterSessionChange() async throws {
        let model = try thread()
        let target = try XCTUnwrap(model.readTarget(viewer(model)))
        CannedFeedURLProtocol.requestHandlers["PUT " + path] = (Data("{}".utf8), 200)
        CannedFeedURLProtocol.suspendResponse(path: path)
        defer { CannedFeedURLProtocol.releaseResponse(path: path) }
        let barrier = CannedFeedURLProtocol.requestBarrier(path: path, method: "PUT")
        let opening = Task { await model.opened(target) }
        _ = try await barrier.wait()
        await model.opened(target)
        await model.setPostRead(true, target: target)
        model.invalidateSession()
        CannedFeedURLProtocol.releaseResponse(path: path)
        await opening.value
        XCTAssertFalse(model.readBookmark.read)
        XCTAssertNil(model.readBookmark.failure)
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["PUT"])
    }
}
