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
            XCTAssertTrue(row.form.failed)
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
