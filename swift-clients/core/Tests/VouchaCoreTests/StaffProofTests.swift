import Foundation
@testable import VouchaAPI
import VouchaCore
import VouchaModels
import XCTest

final class StaffProofTests: XCTestCase {
    private let post = "70000000-0000-7000-8000-000000005543"
    private let token = "70000000-0000-7000-8000-000000005544"

    func testReviewFactsBindRenderedRatingsAndTemplateToProofStatus() throws {
        let decoder = makeVouchaDecoder()
        let status = try decoder.decode(
            StaffProofStatus.self, from: ApiFixtureLoader.data("native.posts.staff-proof.review")
        )
        let envelope = try decoder.decode(
            PostEnvelope.self, from: ApiFixtureLoader.data("native.posts.author-review.ratings")
        )
        var rendered = envelope.post
        XCTAssertFalse(try StaffProofFacts(rendered).matches(status))
        rendered.reviewTopicRatings = try decoder.decode([ReviewRating].self, from: Data("""
        [
          {"topic_id":"70000000-0000-7000-8000-000000005546","topic":{"name":"One"},"rating":5,"order_index":0},
          {"topic_id":"70000000-0000-7000-8000-000000005545","topic":{"name":"Two"},"rating":3,"order_index":1}
        ]
        """.utf8))
        XCTAssertTrue(try StaffProofFacts(rendered).matches(status))
        rendered.experienceTemplateKey = "credit_card"
        XCTAssertFalse(try StaffProofFacts(rendered).matches(status))
    }

    func testExperienceFactsKeepNestedFieldsOutsideTheSummary() throws {
        let decoder = makeVouchaDecoder()
        var post = try decoder.decode(
            PostEnvelope.self, from: ApiFixtureLoader.data("native.posts.experience.create")
        ).post
        let detail = """
        {"topic_ids":["card"],"currency":"usd","credit_limit":{"amount":500,"currency":"usd"},
         "bonus_requirements":[{"spend_amount":100,"days":90}],"result":null}
        """
        let fixture = ApiFixtureLoader.data("native.posts.staff-proof.review")
        var object = try XCTUnwrap(JSONSerialization.jsonObject(with: fixture) as? [String: Any])
        object["proofFacts"] = #"[\#(detail),[],"credit_card"]"#
        let status = try decoder.decode(StaffProofStatus.self, from: JSONSerialization.data(withJSONObject: object))
        post.structuredData = try decoder.decode(ExperienceDetails.self, from: Data(detail.utf8))
        XCTAssertTrue(try StaffProofFacts(post).matches(status))
        let changed = detail.replacingOccurrences(of: "100", with: "101")
        post.structuredData = try decoder.decode(ExperienceDetails.self, from: Data(changed.utf8))
        XCTAssertFalse(try StaffProofFacts(post).matches(status))
    }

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
