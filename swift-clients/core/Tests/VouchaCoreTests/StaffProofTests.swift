import Foundation
@testable import VouchaAPI
import VouchaCore
import XCTest

final class StaffProofTests: XCTestCase {
    private let post = "70000000-0000-7000-8000-000000005543"
    private let token = "70000000-0000-7000-8000-000000005544"

    override func tearDown() {
        InvitationURLProtocol.reset()
        super.tearDown()
    }

    func testProofDownloadRequiresMatchingHeaderAndVerificationUsesExactCamelCase() async throws {
        let client = try APIClient(
            config: AppConfig(baseURL: XCTUnwrap(URL(string: "http://localhost:2999"))),
            cookieStorage: IsolatedHTTPCookieStorage.make(), protocolClasses: [InvitationURLProtocol.self]
        )
        let epoch = client.sessionEpoch
        let file = "GET /api/v1/posts/\(post)/proof/file"
        let verify = "POST /api/v1/posts/\(post)/proof/verify"
        let bytes = Data("%PDF-example".utf8)
        InvitationURLProtocol.requestHandlers = [file: (bytes, 200), verify: (Data(), 204)]
        for header in ["", "other", token] {
            InvitationURLProtocol.setResponseHeaders(["Content-Type": "application/octet-stream", "X-Proof-Id": header])
            do {
                let result = try await client.downloadProof(postId: post, proofId: token, expectedEpoch: epoch)
                XCTAssertEqual(header, token)
                XCTAssertEqual(result, bytes)
            } catch {
                XCTAssertNotEqual(header, token)
            }
        }
        for data in [Data(), Data(count: AuthorProofFile.maximumBytes + 1)] {
            InvitationURLProtocol.requestHandlers[file] = (data, 200)
            do {
                _ = try await client.downloadProof(postId: post, proofId: token, expectedEpoch: epoch)
                XCTFail("Expected an invalid attachment")
            } catch {
                XCTAssertEqual((error as? URLError)?.code, .badServerResponse)
            }
        }
        try await client.verifyProof(postId: post, proofId: token, expectedEpoch: epoch)
        XCTAssertEqual(InvitationURLProtocol.capturedBodies.last ?? nil, "{\"proofId\":\"\(token)\"}")
        InvitationURLProtocol.requestHandlers[verify] = (Data(), 200)
        do {
            try await client.verifyProof(postId: post, proofId: token, expectedEpoch: epoch)
            XCTFail("Expected 204")
        } catch {
            XCTAssertEqual((error as? URLError)?.code, .badServerResponse)
        }
    }
}
