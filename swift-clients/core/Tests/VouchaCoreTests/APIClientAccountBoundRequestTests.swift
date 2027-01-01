import Foundation
#if canImport(FoundationNetworking)
    import FoundationNetworking
#endif
@testable import VouchaAPI
import VouchaCore
import XCTest

final class APIClientAccountBoundRequestTests: XCTestCase {
    private struct EmptyResponse: Decodable {}

    override func tearDown() {
        InvitationURLProtocol.reset()
        super.tearDown()
    }

    @MainActor
    func testPeerRequestFenceNotifiesOnlyLiveEpochObserversWithoutInvalidatingTheAccount() async throws {
        let storage = IsolatedHTTPCookieStorage.make()
        let config = try AppConfig(baseURL: XCTUnwrap(URL(string: "http://localhost:2999")), turnstileSiteKey: "test")
        let client = APIClient(config: config, cookieStorage: storage)
        let peer = APIClient(config: config, cookieStorage: storage)
        let changed = expectation(description: "peer fenced requests")
        let observation = client.observeSessionEpochChanges { changed.fulfill() }
        let invalidation = client.observeSessionInvalidation { _, _ in XCTFail("A fence does not clear cookies") }
        do {
            let removed = client.observeSessionEpochChanges { XCTFail("Observer was removed") }
            withExtendedLifetime(removed) {}
        }
        peer.fenceSessionRequests()
        await fulfillment(of: [changed], timeout: 3)
        withExtendedLifetime((observation, invalidation)) {}
    }

    func testFailedSignOutAllowsFreshReadsOnlyForItsRetainedAccountAndCredentialOwner() async throws {
        let storage = IsolatedHTTPCookieStorage.make()
        let config = try AppConfig(baseURL: XCTUnwrap(URL(string: "http://localhost:2999")), turnstileSiteKey: "test")
        let client = APIClient(config: config, cookieStorage: storage)
        let peer = APIClient(config: config, cookieStorage: storage)
        let original = client.sessionRequestScope
        XCTAssertEqual(client.readEpoch(accountId: "a", scope: original), original.epoch)
        let earlier = peer.fenceSessionRequests(forSignOut: true)
        let current = peer.fenceSessionRequests(forSignOut: true)
        peer.retainAccount("a", afterFailedSignOutAt: earlier)
        XCTAssertNil(client.readEpoch(accountId: "a", scope: original))
        XCTAssertNil(client.readEpoch(accountId: "a", scope: client.sessionRequestScope))
        peer.retainAccount("a", afterFailedSignOutAt: current)
        XCTAssertNil(client.readEpoch(accountId: nil, scope: original))
        XCTAssertNil(client.readEpoch(accountId: "b", scope: original))
        XCTAssertEqual(client.readEpoch(accountId: "a", scope: original), current)
        peer.fenceSessionRequests()
        XCTAssertNil(client.readEpoch(accountId: "a", scope: original))

        try await peer.clearSessionCookiesChecked()
        let replacement = peer.fenceSessionRequests(forSignOut: true)
        peer.retainAccount("a", afterFailedSignOutAt: replacement)
        XCTAssertNil(client.readEpoch(accountId: "a", scope: original))
    }

    func testInlineBatchCannotMoveToAnotherAccount() async throws {
        InvitationURLProtocol.reset()
        let id = "00000000-0000-7000-8000-000000007886"
        let response = Data(#"{"entity_ids":["00000000-0000-7000-8000-000000007886"]}"#.utf8)
        InvitationURLProtocol.requestHandlers = ["PUT /api/v1/bookmarks/batch": (response, 200)]
        let client = try APIClient(
            config: AppConfig(baseURL: XCTUnwrap(URL(string: "http://localhost:2999")), turnstileSiteKey: "test"),
            cookieStorage: IsolatedHTTPCookieStorage.make(), protocolClasses: [InvitationURLProtocol.self]
        )
        let epoch = client.sessionEpoch
        let result = try await client.markArticlesRead([id], viewer: "reader", epoch: epoch)
        guard case let .saved(ids) = result else { return XCTFail("Expected saved IDs") }
        XCTAssertEqual(ids, [id])
        client.fenceSessionRequests()
        do {
            _ = try await client.markArticlesRead([id], viewer: "reader", epoch: epoch)
            XCTFail("A queued read cannot use a replacement session")
        } catch is CancellationError {}
        XCTAssertEqual(InvitationURLProtocol.capturedMethods, ["PUT"])
    }

    func testRequestBoundToAReplacedSessionIsNotSent() async throws {
        InvitationURLProtocol.reset()
        InvitationURLProtocol.requestHandlers = ["DELETE /account": (Data("{}".utf8), 200)]
        let client = try APIClient(
            config: AppConfig(baseURL: XCTUnwrap(URL(string: "http://localhost:2999")), turnstileSiteKey: "test"),
            cookieStorage: IsolatedHTTPCookieStorage.make(), protocolClasses: [InvitationURLProtocol.self]
        )
        let endpoint = Endpoint(.DELETE, path: "/account")
        let epoch = client.sessionEpoch
        let _: EmptyResponse = try await client.send(endpoint, expectedSessionEpoch: epoch)
        XCTAssertEqual(InvitationURLProtocol.capturedMethods, ["DELETE"])

        client.fenceSessionRequests()
        do {
            let _: EmptyResponse = try await client.send(endpoint, expectedSessionEpoch: epoch)
            XCTFail("Expected cancellation")
        } catch is CancellationError {} catch { XCTFail("Unexpected error: \(error)") }
        XCTAssertEqual(InvitationURLProtocol.capturedMethods, ["DELETE"])
    }
}
