import Foundation
import ViewInspector
@testable import VouchaAPI
import VouchaCore
@testable import VouchaFeatures
import VouchaLocalization
import XCTest

@MainActor
final class StaffClaimActionsTests: NativeRouteSurfaceViewModelTestCase {
    func testVerifyRejectAndRevokeOnlyAfterConfirmation() async throws {
        for (action, operation) in [
            (StaffClaimDecision.verify, "verification"),
            (.reject, "rejection"),
            (.revoke, "revocation")
        ] {
            let client = try makeClient()
            let list = "/api/v1/admin/topic-claims"
            let verified = action == .revoke
            let page = try claimPage(verified: verified)
            CannedFeedURLProtocol.handlers[list] = try (JSONSerialization.data(withJSONObject: page), 200)
            let model = PendingTopicClaimsModel(verified: verified)
            await model.load(client)
            let request = try XCTUnwrap(CannedFeedURLProtocol.capturedURLs.last)
            let query = URLComponents(url: request, resolvingAgainstBaseURL: false)?.queryItems
            XCTAssertEqual(query?.first { $0.name == "verified_only" }?.value, verified ? "true" : nil)
            let id = try XCTUnwrap(model.pages.items.first?.id)
            let path = "\(list)/\(id)/\(operation)"
            CannedFeedURLProtocol.queuedHandlers[path] = [
                (Data(), 503, 0), (ApiFixtureLoader.data("native.moderation.topic-claims." + operation), 200, 0)
            ]
            let row = StaffClaimActions(model: model, client: client, id: id)
            try row.inspect().find(button: uiEnglish(action.title)).tap()
            XCTAssertEqual(row.form.selection, action)
            XCTAssertTrue(CannedFeedURLProtocol.capturedRequests.allSatisfy { $0.url.path != path })
            if action != .verify {
                XCTAssertFalse(row.form.canConfirm)
                try row.inspect().find(ViewType.TextField.self).setInput("  Evidence changed  ")
            }
            try row.inspect().find(button: uiEnglish(.nativeSwiftCommonConfirm)).tap()
            let failed = try XCTUnwrap(row.form.task)
            await failed.value
            XCTAssertNotNil(row.form.failure)
            XCTAssertEqual(model.pages.items.first?.id, id)
            XCTAssertEqual(row.form.reason, action == .verify ? "" : "  Evidence changed  ")
            try row.inspect().find(button: uiEnglish(.nativeSwiftCommonConfirm)).tap()
            let accepted = try XCTUnwrap(row.form.task)
            await accepted.value
            XCTAssertTrue(model.pages.items.isEmpty)
            let writes = CannedFeedURLProtocol.capturedRequests.filter { $0.url.path == path }
            XCTAssertEqual(writes.map(\.method), ["POST", "POST"])
            if action != .verify {
                let body = try XCTUnwrap(writes.last?.body)
                let fields = try JSONDecoder().decode([String: String].self, from: Data(body.utf8))
                XCTAssertEqual(fields, ["\(operation)_reason": "Evidence changed"])
            }
        }
    }

    func testCancelAndSessionChangePreventAClaimDecision() async throws {
        let client = try makeClient()
        let list = "/api/v1/admin/topic-claims"
        CannedFeedURLProtocol.handlers[list] = (ApiFixtureLoader.data("native.moderation.topic-claims.pending"), 200)
        let model = PendingTopicClaimsModel()
        await model.load(client)
        let id = try XCTUnwrap(model.pages.items.first?.id)
        let row = StaffClaimActions(model: model, client: client, id: id)
        try row.inspect().find(button: uiEnglish(StaffClaimDecision.reject.title)).tap()
        try row.inspect().find(ViewType.TextField.self).setInput("Private decision note")
        try row.inspect().find(button: uiEnglish(.nativeSwiftCommonCancel)).tap()
        XCTAssertNil(row.form.selection)
        XCTAssertTrue(row.form.reason.isEmpty)

        try row.inspect().find(button: uiEnglish(StaffClaimDecision.verify.title)).tap()
        client.fenceSessionRequests()
        try row.inspect().find(button: uiEnglish(.nativeSwiftCommonConfirm)).tap()
        XCTAssertNil(row.form.task)
        XCTAssertEqual(CannedFeedURLProtocol.capturedRequests.map(\.method), ["GET"])
    }

    func testMissingClaimLeavesQueueWithNoticeAfterHeldDecision() async throws {
        for verified in [false, true] {
            let client = try makeClient()
            let model = PendingTopicClaimsModel(verified: verified)
            let list = PendingTopicClaimsList(model: model, client: client)
            var page = try claimPage(verified: verified)
            let path = "/api/v1/admin/topic-claims"
            let finalPage = try JSONSerialization.data(withJSONObject: page)
            page["page_info"] = ["has_next_page": true, "end_cursor": "overlap"]
            CannedFeedURLProtocol.queuedHandlers[path] = try [
                (JSONSerialization.data(withJSONObject: page), 200, 0), (finalPage, 200, 0)
            ]
            await model.load(client)
            let claim = try XCTUnwrap(model.pages.items.first)
            let action: StaffClaimDecision = verified ? .revoke : .verify
            let operation = verified ? "revocation" : "verification"
            let decision = "\(path)/\(claim.id)/\(operation)"
            CannedFeedURLProtocol.handlers[decision] = (Data(), 404)
            CannedFeedURLProtocol.suspendResponse(path: decision)
            defer { CannedFeedURLProtocol.releaseResponse(path: decision) }
            let row = StaffClaimActions(model: model, client: client, id: claim.id)
            try row.inspect().find(button: uiEnglish(action.title)).tap()
            if verified {
                try row.inspect().find(ViewType.TextField.self).setInput("Changed")
            }
            try row.inspect().find(button: uiEnglish(.nativeSwiftCommonConfirm)).tap()
            let task = try XCTUnwrap(row.form.task)
            let held = await CannedFeedURLProtocol.waitForSuspendedResponse(path: decision)
            XCTAssertTrue(held)
            XCTAssertNoThrow(try row.inspect().find(ViewType.ProgressView.self))
            XCTAssertFalse(row.form.canConfirm)
            CannedFeedURLProtocol.releaseResponse(path: decision)
            await task.value
            XCTAssertTrue(model.pages.items.isEmpty)
            XCTAssertThrowsError(try list.inspect().find(StaffClaimActions.self))
            XCTAssertNoThrow(try list.inspect().find(text: uiEnglish(.nativeSwiftRouteSurfaceUnavailable)))
            XCTAssertNoThrow(try list.inspect().find(text: claim.topicName))
            try list.inspect().find(button: uiEnglish(.nativeCommonOk)).tap()
            XCTAssertThrowsError(try list.inspect().find(text: uiEnglish(.nativeSwiftRouteSurfaceUnavailable)))
            XCTAssertTrue(model.pages.hasMore)
            await model.load(client)
            XCTAssertFalse(model.pages.hasMore)
            XCTAssertTrue(model.pages.items.isEmpty)
        }
    }

    func testRefusedReasonRemainsEditableWithServerFeedback() async throws {
        let client = try makeClient()
        let path = "/api/v1/admin/topic-claims"
        CannedFeedURLProtocol.handlers[path] = (ApiFixtureLoader.data("native.moderation.topic-claims.pending"), 200)
        let model = PendingTopicClaimsModel()
        await model.load(client)
        let id = try XCTUnwrap(model.pages.items.first?.id)
        let row = StaffClaimActions(model: model, client: client, id: id)
        let rejection = "\(path)/\(id)/rejection"
        CannedFeedURLProtocol.handlers[rejection] = (Data(#"{"message":"Reason too short"}"#.utf8), 422)
        try row.inspect().find(button: uiEnglish(StaffClaimDecision.reject.title)).tap()
        try row.inspect().find(ViewType.TextField.self).setInput("Short")
        try row.inspect().find(button: uiEnglish(.nativeSwiftCommonConfirm)).tap()
        let task = try XCTUnwrap(row.form.task)
        await task.value
        XCTAssertNoThrow(try row.inspect().find(text: "Reason too short"))
        XCTAssertEqual(row.form.reason, "Short")
        XCTAssertTrue(row.form.canConfirm)
        XCTAssertEqual(model.pages.items.first?.id, id)
    }

    func testLateMissingClaimFromAnotherSessionDoesNotChangeTheQueue() async throws {
        let client = try makeClient()
        let path = "/api/v1/admin/topic-claims"
        CannedFeedURLProtocol.handlers[path] = (ApiFixtureLoader.data("native.moderation.topic-claims.pending"), 200)
        let model = PendingTopicClaimsModel()
        await model.load(client)
        let id = try XCTUnwrap(model.pages.items.first?.id)
        let decision = "\(path)/\(id)/verification"
        CannedFeedURLProtocol.handlers[decision] = (Data(), 404)
        CannedFeedURLProtocol.suspendResponse(path: decision)
        defer { CannedFeedURLProtocol.releaseResponse(path: decision) }
        let form = StaffClaimForm()
        form.selection = .verify
        form.confirm(model: model, client: client, id: id)
        let task = try XCTUnwrap(form.task)
        let held = await CannedFeedURLProtocol.waitForSuspendedResponse(path: decision)
        XCTAssertTrue(held)
        client.fenceSessionRequests()
        await model.load(client)
        CannedFeedURLProtocol.releaseResponse(path: decision)
        await task.value
        XCTAssertEqual(model.pages.items.first?.id, id)
        XCTAssertNil(model.unavailableTopic)
        XCTAssertNil(form.failure)
    }

    private func claimPage(verified: Bool) throws -> [String: Any] {
        var page = try XCTUnwrap(JSONSerialization.jsonObject(
            with: ApiFixtureLoader.data("native.moderation.topic-claims.pending")
        ) as? [String: Any])
        if verified {
            let result = try XCTUnwrap(JSONSerialization.jsonObject(
                with: ApiFixtureLoader.data("native.moderation.topic-claims.verification")
            ) as? [String: Any])
            page["claims"] = try [XCTUnwrap(result["claim"])]
        }
        return page
    }
}
