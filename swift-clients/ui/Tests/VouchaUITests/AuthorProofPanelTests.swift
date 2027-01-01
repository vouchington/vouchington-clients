import Foundation
import Observation
import ViewInspector
import VouchaAPI
@testable import VouchaFeatures
import VouchaLocalization
import VouchaModels
import VouchaTestSupport
import XCTest

@MainActor
final class AuthorProofPanelTests: NativeRouteSurfaceViewModelTestCase {
    private let id = "70000000-0000-7000-8000-000000005541"
    private var path: String {
        "/api/v1/posts/\(id)/proof"
    }

    private var requested: Data {
        ApiFixtureLoader.data("native.posts.author-proof.requested")
    }

    private var attached: Data {
        ApiFixtureLoader.data("native.posts.author-proof.attached")
    }

    private func surface(
        viewer: String? = "author",
        type: PostType = .discussion
    ) throws -> NativeCommentThreadSurface {
        let view = try NativeCommentThreadSurface(
            client: makeClient(), routeMatch: nil, currentUserId: viewer, isSignedIn: viewer != nil,
            showSignIn: {}
        )
        view.viewModel.rootPost = Post(
            id: id, slug: nil, postType: type, title: nil, markdown: "Body", html: nil,
            parentId: nil, rootId: id, createdById: "author", createdAt: .now, broadcast: .everyone,
            privacy: .public, isAnonymous: false, communityId: nil, clearanceStatus: nil
        )
        return view
    }

    private func file(_ bytes: Data) throws -> URL {
        let url = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        try bytes.write(to: url)
        addTeardownBlock { try FileManager.default.removeItem(at: url) }
        return url
    }

    func testOnlySignedInAuthorSeesPanelForNonCommentRoot() throws {
        _ = try surface().inspect().find(AuthorProofPanel.self)
        for other in try [surface(viewer: nil), surface(viewer: "other"), surface(type: .comment)] {
            XCTAssertThrowsError(try other.inspect().find(AuthorProofPanel.self))
        }
        XCTAssertThrowsError(try surface(type: .topicRecommendation).inspect().find(AuthorProofPanel.self))
        let reviewed = try surface()
        for state in [CommunityReviewState.communityRejected, .communityRemoved] {
            reviewed.viewModel.communityReviewState = state
            XCTAssertThrowsError(try reviewed.inspect().find(AuthorProofPanel.self))
        }
        reviewed.viewModel.communityReviewState = .automodHeld
        _ = try reviewed.inspect().find(AuthorProofPanel.self)
        let signedOut = try surface()
        signedOut.viewModel.invalidateSession()
        XCTAssertThrowsError(try signedOut.inspect().find(AuthorProofPanel.self))
        XCTAssertTrue(CannedFeedURLProtocol.capturedMethods.isEmpty)
    }

    func testSelectionUploadAndConfirmedRemovalRefreshStatus() async throws {
        let model = try AuthorProofModel(thread: surface().viewModel, postId: id)
        let panel = AuthorProofPanel(model: model)
        CannedFeedURLProtocol.queuedHandlers[path] = [(requested, 200, 0), (attached, 200, 0), (requested, 200, 0)]
        CannedFeedURLProtocol.requestHandlers["POST " + path] = (Data(), 204)
        CannedFeedURLProtocol.requestHandlers["DELETE " + path] = (Data(), 204)
        CannedFeedURLProtocol.handlers["/api/v1/posts/" + id] = (Data(), 503)
        await model.load()
        _ = try panel.inspect().find(text: "No proof attached.")
        let date = try XCTUnwrap(model.status?.proofRequestedUntil)
        let deadline = UiMessage(.sharedProofRequestedUntil, dateParameters: [
            "deadline": .init(date, dateStyle: .abbreviated, timeStyle: .standard)
        ])
        _ = try panel.inspect().find(text: UiMessages.string(deadline, locale: .current))
        XCTAssertTrue(try panel.inspect().find(button: "Upload proof").isDisabled())
        try panel.inspect().find(button: "Proof file (PNG, JPEG, or PDF, up to 1 MiB)").tap()
        XCTAssertTrue(model.choosingFile)
        model.choosingFile = false
        for bytes in [Data(), Data("bad".utf8), Data(count: 1_048_577)] {
            try await model.select(file(bytes))
            _ = try panel.inspect().find(text: "Choose a PNG, JPEG, or PDF file no larger than 1 MiB.")
            XCTAssertNil(model.selection)
        }
        let bytes = Data("%PDF-example".utf8)
        try await model.select(file(bytes))
        XCTAssertFalse(try panel.inspect().find(button: "Upload proof").isDisabled())
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["GET"])
        try await perform("POST", model: model) {
            try panel.inspect().find(button: "Upload proof").tap()
        }
        _ = try panel.inspect().find(text: "Proof uploaded")
        _ = try panel.inspect().find(text: "Proof attached.")
        XCTAssertNil(model.selection)
        try panel.inspect().find(button: "Remove proof").tap()
        XCTAssertTrue(model.confirmingRemoval)
        XCTAssertFalse(CannedFeedURLProtocol.capturedMethods.contains("DELETE"))
        let dialog = try panel.inspect().find(ViewType.VStack.self).confirmationDialog()
        try dialog.actions().find(button: "Cancel").tap()
        XCTAssertFalse(CannedFeedURLProtocol.capturedMethods.contains("DELETE"))
        model.confirmingRemoval = false
        try panel.inspect().find(button: "Remove proof").tap()
        try await perform("DELETE", model: model) {
            let confirmation = try panel.inspect().find(ViewType.VStack.self).confirmationDialog()
            try confirmation.actions().find(button: "Remove proof").tap()
        }
        _ = try panel.inspect().find(text: "Proof removed")
        _ = try panel.inspect().find(text: "No proof attached.")
        let requests = CannedFeedURLProtocol.capturedRequests.filter { $0.url.path == path }
        XCTAssertEqual(requests.map(\.method), ["GET", "POST", "GET", "DELETE", "GET"])
        XCTAssertTrue(requests.first(where: { $0.method == "POST" })?.body?
            .contains(bytes.base64EncodedString()) == true)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount("/api/v1/posts/" + id), 2)
    }

    func testDelayedEditReadKeepsNewerProofStatusAndAppliesOtherChanges() async throws {
        let thread = try surface().viewModel
        let client = try XCTUnwrap(thread.client)
        let model = AuthorProofModel(thread: thread, postId: id)
        thread.rootPost?.proofVerified = true
        let detail = "/api/v1/posts/" + id
        let prior = Data("""
        {"post":{
          "id":"\(id)","post_type":"discussion","title":"Root","markdown":"Edited","created_by_id":"author",
          "created_at":"2026-01-01T00:00:00Z","broadcast":"everyone","privacy":"public","is_anonymous":false,
          "community_id":null,"root_post_id":null,"deleted_at":null,"deleted_by_id":null,"locked_at":null,
          "locked_by_id":null,"archived_at":null,"archived_by_id":null,"clearance_reason":null,
          "clearance_updated_at":null,"updated_by_id":null,"proof_verified":true
        }}
        """.utf8)
        CannedFeedURLProtocol.handlers[detail] = (prior, 200)
        CannedFeedURLProtocol.handlers[path] = (requested, 200)
        CannedFeedURLProtocol.suspendResponse(path: detail)
        defer { CannedFeedURLProtocol.releaseResponse(path: detail) }
        let barrier = CannedFeedURLProtocol.requestBarrier(path: detail, method: "GET")
        let edit = Task {
            await thread.refreshAfterEdit(client: client, edit: thread.editSequence, loads: thread.loadSequence)
        }
        _ = try await barrier.wait()
        await model.load()
        XCTAssertEqual(thread.rootPost?.proofVerified, false)
        CannedFeedURLProtocol.releaseResponse(path: detail)
        await edit.value
        XCTAssertEqual(thread.rootPost?.markdown, "Edited")
        XCTAssertEqual(thread.rootPost?.proofVerified, false)
    }

    func testRemovingVerifiedProofClearsTheBadgeEvenIfBothReloadsFail() async throws {
        let thread = try surface().viewModel
        let model = AuthorProofModel(thread: thread, postId: id)
        let verified = Data(#"{"hasProof":true,"proofVerified":true,"legalHold":false}"#.utf8)
        CannedFeedURLProtocol.queuedHandlers[path] = [(verified, 200, 0), (Data(), 503, 0)]
        CannedFeedURLProtocol.requestHandlers["DELETE " + path] = (Data(), 204)
        CannedFeedURLProtocol.handlers["/api/v1/posts/" + id] = (Data(), 503)
        await model.load()
        XCTAssertEqual(thread.rootPost?.proofVerified, true)
        await model.remove()
        XCTAssertEqual(thread.rootPost?.proofVerified, false)
        XCTAssertTrue(model.loadFailed)
    }

    func testProofUploadAndRemovalExplainRefusalsAndRefreshWithoutRepeatingTheWrite() async throws {
        let model = try AuthorProofModel(thread: surface().viewModel, postId: id)
        let panel = AuthorProofPanel(model: model)
        let conflict = Data(#"{"message":"Proof is already attached or the deadline has passed"}"#.utf8)
        let restriction = Data(#"{"error":{"message":"Only approved members may contribute."}}"#.utf8)
        CannedFeedURLProtocol.queuedHandlers[path] = [(requested, 200, 0), (attached, 200, 0), (attached, 200, 0)]
        CannedFeedURLProtocol.requestHandlers["POST " + path] = (conflict, 409)
        CannedFeedURLProtocol.requestHandlers["DELETE " + path] = (restriction, 403)
        await model.load()
        try await model.select(file(Data("%PDF-proof".utf8)))
        await model.upload()
        _ = try panel.inspect().find(text: "Proof is already attached or the deadline has passed")
        _ = try panel.inspect().find(button: "Remove proof")

        await model.remove()
        _ = try panel.inspect().find(text: "Only approved members may contribute.")
        XCTAssertThrowsError(try panel.inspect().find(text: "Proof is already attached or the deadline has passed"))
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["GET", "POST", "GET", "DELETE", "GET"])
    }

    func testARefusalFromAnEarlierSessionCannotReachThePanel() async throws {
        let thread = try surface().viewModel
        let model = AuthorProofModel(thread: thread, postId: id)
        CannedFeedURLProtocol.handlers[path] = (attached, 200)
        CannedFeedURLProtocol.requestHandlers["DELETE " + path] = (Data(#"{"message":"Old refusal"}"#.utf8), 409)
        await model.load()
        CannedFeedURLProtocol.suspendResponse(path: path)
        defer { CannedFeedURLProtocol.releaseResponse(path: path) }
        let barrier = CannedFeedURLProtocol.requestBarrier(path: path, method: "DELETE")
        let removal = Task { await model.remove() }
        _ = try await barrier.wait()
        thread.client?.fenceSessionRequests()
        CannedFeedURLProtocol.releaseResponse(path: path)
        await removal.value
        XCTAssertNil(model.message)
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["GET", "DELETE"])
    }

    func testFailedLoadAndLostRemoveResponseRecoverWithoutRepeatingDelete() async throws {
        let model = try AuthorProofModel(thread: surface().viewModel, postId: id)
        let panel = AuthorProofPanel(model: model)
        let held = Data(#"{"hasProof":true,"proofVerified":false,"legalHold":true}"#.utf8)
        CannedFeedURLProtocol.queuedHandlers[path] = [(Data(), 503, 0), (attached, 200, 0), (held, 200, 0)]
        CannedFeedURLProtocol.requestHandlers["DELETE " + path] = (Data("internal".utf8), 409)
        await model.load()
        _ = try panel.inspect().find(text: "Could not load proof.")
        _ = try panel.inspect().find(button: "Retry loading proof")
        await model.load()
        await model.remove()
        _ = try panel.inspect().find(text: "Could not update proof.")
        _ = try panel.inspect().find(text: "A legal hold blocks deletion.")
        XCTAssertThrowsError(try panel.inspect().find(button: "Remove proof"))
        await model.remove()
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["GET", "GET", "DELETE", "GET"])
    }

    private func perform(_ method: String, model: AuthorProofModel, tap: () throws -> Void) async throws {
        CannedFeedURLProtocol.suspendResponse(path: path)
        defer { CannedFeedURLProtocol.releaseResponse(path: path) }
        let barrier = CannedFeedURLProtocol.requestBarrier(path: path, method: method)
        try tap()
        _ = try await barrier.wait()
        XCTAssertTrue(model.busy)
        let completed = expectation(description: "The panel finished refreshing")
        withObservationTracking {
            _ = model.busy
        } onChange: {
            completed.fulfill()
        }
        CannedFeedURLProtocol.releaseResponse(path: path)
        await fulfillment(of: [completed], timeout: 3)
    }

    func testSessionChangeAndDisappearancePreventStaleUploads() async throws {
        let thread = try surface().viewModel
        let model = AuthorProofModel(thread: thread, postId: id)
        CannedFeedURLProtocol.handlers[path] = (requested, 200)
        await model.load()
        try await model.select(file(Data("%PDF-file".utf8)))
        XCTAssertNotNil(model.selection)
        thread.client?.fenceSessionRequests()
        await model.upload()
        model.clear()
        XCTAssertNil(model.selection)
        XCTAssertNil(model.status)
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["GET"])
    }
}
