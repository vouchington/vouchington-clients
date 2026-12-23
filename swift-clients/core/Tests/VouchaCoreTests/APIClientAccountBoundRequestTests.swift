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
