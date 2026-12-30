import Foundation
import Observation
import ViewInspector
@testable import VouchaAPI
import VouchaCore
import VouchaDesignSystem
@testable import VouchaFeatures
import XCTest

@MainActor
final class PendingTopicClaimsTests: NativeRouteSurfaceViewModelTestCase {
    func testTopicQueueRequiresSignedInSiteStaff() throws {
        let client = try makeClient()
        for (admin, moderator, signedIn, expected) in [
            (false, false, true, false), (true, false, true, true),
            (false, true, true, true), (false, true, false, false)
        ] {
            let surface = try NativeRouteDestinationSurface(
                entry: entry(for: .topicsBrowse), client: client, routeMatch: nil, routeQuery: nil,
                isSignedIn: signedIn, currentUserId: "viewer", isAdministrator: admin,
                isSiteModerator: moderator, showSignIn: {}
            )
            let queues = try surface.destinationContent.inspect().findAll(NativePendingTopicClaims.self)
            XCTAssertEqual(queues.count, expected ? 1 : 0)
        }
    }

    func testClaimsSheetHasAPersistentDismissButtonBeforeLoading() throws {
        let list = try PendingTopicClaimsList(client: makeClient())
        let inset = try list.inspect().scrollView().safeAreaInset()
        XCTAssertNoThrow(try inset.find(StaffDetailDismissButton.self).find(button: uiEnglish(.nativeCommonDone)))
    }

    func testClaimantLabelDistinguishesDeletedFromUnnamed() async throws {
        let path = "/api/v1/admin/topic-claims"
        let data = ApiFixtureLoader.data("native.moderation.topic-claims.pending")
        var payload = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
        var row = try XCTUnwrap((payload["claims"] as? [[String: Any]])?.first)
        let userId = try XCTUnwrap(row["claimant_user_id"] as? String)
        let client = try makeClient()
        for deleted in [false, true] {
            row["claimant_is_deleted"] = deleted
            row["claimant_username"] = deleted ? "retained" : nil
            payload["claims"] = [row]
            CannedFeedURLProtocol.handlers[path] = try (JSONSerialization.data(withJSONObject: payload), 200)
            let model = PendingTopicClaimsModel()
            await model.load(client)
            let list = try PendingTopicClaimsList(model: model, client: client).inspect()
            XCTAssertNoThrow(try list.find(text: deleted ? "Deleted user" : "Unnamed user"))
            XCTAssertThrowsError(try list.find(text: "retained"))
            XCTAssertThrowsError(try list.find(text: userId))
        }
    }

    func testAdministratorContinuesFromTheRenderedQueue() async throws {
        let path = "/api/v1/admin/topic-claims"
        let data = ApiFixtureLoader.data("native.moderation.topic-claims.pending")
        var first = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
        first["page_info"] = ["has_next_page": true, "end_cursor": "opaque+/="]
        let next = try XCTUnwrap(String(data: data, encoding: .utf8))
            .replacingOccurrences(of: "000000000401", with: "000000000402")
            .replacingOccurrences(of: "Example topic", with: "Next topic")
        CannedFeedURLProtocol.queuedHandlers[path] = try [
            (JSONSerialization.data(withJSONObject: first), 200, 0),
            (Data(next.utf8), 200, 0)
        ]
        let client = try makeClient()
        let model = PendingTopicClaimsModel()
        let list = PendingTopicClaimsList(model: model, client: client)
        try await list.inspect().scrollView().callTask()
        XCTAssertNoThrow(try list.inspect().find(text: "Public registry entry"))
        let control = try list.inspect().find(HybridPaginationControl.self).find(ViewType.Button.self)
        let loaded = expectation(description: "second page rendered")
        var active = true
        defer { active = false }
        func observe() {
            guard active else { return }
            if model.pages.items.count == 2 {
                active = false
                loaded.fulfill()
                return
            }
            withObservationTracking { _ = model.pages.items } onChange: {
                Task { @MainActor in observe() }
            }
        }
        observe()
        try control.tap()
        await fulfillment(of: [loaded], timeout: 2)
        XCTAssertNoThrow(try list.inspect().find(text: "Example topic"))
        XCTAssertNoThrow(try list.inspect().find(text: "Next topic"))
        XCTAssertFalse(model.pages.hasMore)
        let requests = CannedFeedURLProtocol.capturedRequests.filter { $0.url.path == path }
        XCTAssertEqual(requests.count, 2)
        let url = try XCTUnwrap(requests.last?.url)
        let items = URLComponents(url: url, resolvingAgainstBaseURL: false)?.queryItems
        XCTAssertEqual(items?.first { $0.name == "after" }?.value, "opaque+/=")
        try list.inspect().scrollView().callOnDisappear()
        XCTAssertTrue(model.pages.items.isEmpty)
    }

    func testEmptyStateRequiresASuccessfulTerminalPage() throws {
        let model = PendingTopicClaimsModel()
        let list = try PendingTopicClaimsList(model: model, client: makeClient())
        let empty = uiEnglish(.nativeSwiftRouteSurfaceNoResults)
        XCTAssertThrowsError(try list.inspect().find(text: empty))
        let request = try XCTUnwrap(model.pages.beginNextPage())
        XCTAssertThrowsError(try list.inspect().find(text: empty))
        XCTAssertNoThrow(try list.inspect().find(ViewType.ProgressView.self))
        model.pages.complete(request, items: [], endCursor: nil, hasNextPage: false)
        XCTAssertNoThrow(try list.inspect().find(text: empty))
        XCTAssertThrowsError(try list.inspect().find(ViewType.ProgressView.self))
    }

    func testVerifiedPagesUseTheirOwnCursorAndStopOnARepeatedCursor() async throws {
        let client = try makeClient()
        let path = "/api/v1/admin/topic-claims"
        let data = ApiFixtureLoader.data("native.moderation.topic-claims.verification")
        let result = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
        let page: [String: Any] = try [
            "claims": [XCTUnwrap(result["claim"])],
            "page_info": ["has_next_page": true, "end_cursor": "verified+/="]
        ]
        CannedFeedURLProtocol.handlers[path] = try (JSONSerialization.data(withJSONObject: page), 200)
        let model = PendingTopicClaimsModel(verified: true)
        await model.load(client)
        XCTAssertTrue(model.pages.hasMore)
        await model.load(client)
        XCTAssertEqual(model.pages.items.count, 1)
        XCTAssertFalse(model.pages.hasMore)
        let requests = CannedFeedURLProtocol.capturedURLs.filter { $0.path == path }
        XCTAssertEqual(requests.count, 2)
        for (index, request) in requests.enumerated() {
            let items = URLComponents(url: request, resolvingAgainstBaseURL: false)?.queryItems
            XCTAssertEqual(items?.first { $0.name == "verified_only" }?.value, "true")
            XCTAssertEqual(items?.first { $0.name == "after" }?.value, index == 0 ? nil : "verified+/=")
        }
    }

    func testPendingQueueReleasesItsRequestAfterFailure() async throws {
        let path = "/api/v1/admin/topic-claims"
        CannedFeedURLProtocol.handlers[path] = (Data(), 503)
        let client = try makeClient()
        let model = PendingTopicClaimsModel()
        await model.load(client)
        let list = PendingTopicClaimsList(model: model, client: client)
        XCTAssertThrowsError(try list.inspect().find(text: uiEnglish(.nativeSwiftRouteSurfaceNoResults)))
        XCTAssertNoThrow(try list.inspect().find(text: uiEnglish(.nativeCommonRetry)))
        XCTAssertNotNil(model.pages.lastError)
        XCTAssertFalse(model.pages.isLoading)
        CannedFeedURLProtocol.handlers[path] = (ApiFixtureLoader.data("native.moderation.topic-claims.pending"), 200)
        await model.load(client)
        XCTAssertNil(model.pages.lastError)
        XCTAssertEqual(model.pages.items.first?.topicName, "Example topic")
    }
}
