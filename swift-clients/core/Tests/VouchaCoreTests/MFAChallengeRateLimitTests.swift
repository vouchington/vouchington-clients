import Foundation
#if canImport(FoundationNetworking)
    import FoundationNetworking
#endif
@testable import VouchaAPI
import VouchaCore
import XCTest

final class MFAChallengeRateLimitTests: XCTestCase {
    func testOnlyCurrentSecondStepResponsesWithValidFutureDeadlinesGetGuidance() async throws {
        let url = try XCTUnwrap(URL(string: "https://voucha.test"))
        let now = Date(timeIntervalSince1970: 1_767_225_600)
        let client = APIClient(config: AppConfig(baseURL: url), now: { now })
        let path = "/api/v1/auth/mfa/totp/verification"
        for header in [
            "75",
            "Thu, 01 Jan 2026 00:01:15 GMT",
            "Wed, 31 Dec 2025 23:59:59 GMT",
            "0",
            "-5",
            "1.2",
            "+4",
            "999999999999999999",
            "invalid"
        ] {
            let response = try XCTUnwrap(HTTPURLResponse(
                url: url, statusCode: 429, httpVersion: nil, headerFields: ["Retry-After": header]
            ))
            let article = Endpoint.markRssFeedItemRead(rssFeedItemId: "a").path
            for endpoint in [path, article, "/api/v1/my/identity", Endpoint.markPostRead(postId: "p").path] {
                let valid = ["75", "Thu, 01 Jan 2026 00:01:15 GMT"].contains(header)
                do {
                    try await client.validate(response: response, data: Data(), endpointPath: endpoint)
                    XCTFail("Expected refusal")
                } catch let failure as ArticleReadRateLimit {
                    XCTAssertEqual(endpoint, article)
                    XCTAssertEqual(failure.retryAt, valid ? now.addingTimeInterval(75) : nil)
                } catch let failure as MFAChallengeRateLimit {
                    XCTAssertEqual(endpoint, path)
                    XCTAssertTrue(valid, header)
                    XCTAssertEqual(failure.retryAt, now.addingTimeInterval(75))
                } catch let failure as VouchaError {
                    XCTAssertNotEqual(endpoint, article)
                    XCTAssertFalse(valid && endpoint == path, header)
                    XCTAssertEqual(failure.apiStatusCode, 429)
                }
            }
        }
    }
}
