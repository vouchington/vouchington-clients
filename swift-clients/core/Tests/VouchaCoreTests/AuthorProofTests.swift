import Foundation
@testable import VouchaAPI
import VouchaCore
import XCTest

final class AuthorProofTests: XCTestCase {
    private let post = "70000000-0000-7000-8000-000000005541"

    override func tearDown() {
        InvitationURLProtocol.reset()
        super.tearDown()
    }

    func testAcceptedSignaturesAndSizeBoundary() {
        var pdf = Data("%PDF-".utf8)
        pdf.append(Data(count: AuthorProofFile.maximumBytes - pdf.count))
        XCTAssertNotNil(AuthorProofFile(pdf))
        pdf.append(0)
        XCTAssertNil(AuthorProofFile(pdf))
        XCTAssertNotNil(AuthorProofFile(Data([0xFF, 0xD8, 0xFF])))
        XCTAssertNotNil(AuthorProofFile(Data([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])))
        XCTAssertNil(AuthorProofFile(Data()))
        XCTAssertNil(AuthorProofFile(Data("not a file".utf8)))
    }

    func testOnlyStructuredProofRefusalsSupplyDisplayText() async throws {
        let client = try APIClient(
            config: AppConfig(baseURL: XCTUnwrap(URL(string: "http://localhost:2999"))),
            cookieStorage: IsolatedHTTPCookieStorage.make(), protocolClasses: [InvitationURLProtocol.self]
        )
        let cases: [(Int, String, String?)] = [
            (409, #"{"message":"  Post is under legal hold  "}"#, "Post is under legal hold"),
            (403, #"{"error":{"message":"Only members may contribute."}}"#, "Only members may contribute."),
            (409, #"{"message":"  "}"#, nil),
            (409, #"{"message":"Cannot open /private/tmp/report.pdf"}"#, nil),
            (409, #"{"message":"Cannot read C:\\files\\proof.pdf"}"#, nil),
            (409, #"{"message":"Failure\ntrace"}"#, nil),
            (409, #"{"detail":"Internal error"}"#, nil),
            (503, #"{"message":"Internal error"}"#, nil),
            (408, #"{"message":"Gateway timeout"}"#, nil)
        ]
        for (status, body, expected) in cases {
            InvitationURLProtocol.requestHandlers["DELETE /api/v1/posts/\(post)/proof"] = (Data(body.utf8), status)
            do {
                try await client.updateAuthorProof(postId: post, change: .remove, expectedEpoch: client.sessionEpoch)
                XCTFail("Expected refusal")
            } catch {
                XCTAssertEqual((error as? AuthorProofRefusal)?.message, expected)
            }
        }
    }

    func testAuthorMutationsUseExactJSONAndRejectUnexpectedSuccessStatus() async throws {
        let path = "/api/v1/posts/\(post)/proof"
        InvitationURLProtocol.requestHandlers = [
            "POST " + path: (Data(), 204),
            "DELETE " + path: (Data(), 204)
        ]
        let client = try APIClient(
            config: AppConfig(baseURL: XCTUnwrap(URL(string: "http://localhost:2999"))),
            cookieStorage: IsolatedHTTPCookieStorage.make(), protocolClasses: [InvitationURLProtocol.self]
        )
        let bytes = Data("%PDF-example".utf8)
        let file = try XCTUnwrap(AuthorProofFile(bytes))
        let epoch = client.sessionEpoch
        try await client.updateAuthorProof(postId: post, change: .upload(file), expectedEpoch: epoch)
        try await client.updateAuthorProof(postId: post, change: .remove, expectedEpoch: epoch)
        XCTAssertEqual(InvitationURLProtocol.capturedMethods, ["POST", "DELETE"])
        let body = try XCTUnwrap(InvitationURLProtocol.capturedBodies[0])
        XCTAssertEqual(try JSONDecoder().decode([String: String].self, from: Data(body.utf8)), [
            "contentBase64": bytes.base64EncodedString()
        ])
        XCTAssertNil(InvitationURLProtocol.capturedBodies[1])
        InvitationURLProtocol.requestHandlers["DELETE " + path] = (Data("{}".utf8), 200)
        do {
            try await client.updateAuthorProof(postId: post, change: .remove, expectedEpoch: epoch)
            XCTFail("Expected HTTP 204")
        } catch let error as URLError {
            XCTAssertEqual(error.code, .badServerResponse)
        }
    }
}
