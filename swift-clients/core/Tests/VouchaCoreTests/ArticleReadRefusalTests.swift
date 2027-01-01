import Foundation
#if canImport(FoundationNetworking)
    import FoundationNetworking
#endif
@testable import VouchaAPI
import VouchaCore
import XCTest

final class ArticleReadRefusalTests: XCTestCase {
    func testReadRefusalKeepsOnlyPublicFeedbackAndTheHeaderOverridesTheBody() async throws {
        let url = try XCTUnwrap(URL(string: "https://voucha.test"))
        let now = Date(timeIntervalSince1970: 1_767_225_600)
        let client = APIClient(config: AppConfig(baseURL: url), now: { now })
        let path = Endpoint.markRssFeedItemUnread(rssFeedItemId: "a").path
        let body = Data(#"{"error":{"user_error_text":" Update your plan. ","retry_after_seconds":40}}"#.utf8)
        for status in [401, 403, 422, 429, 500] {
            let headers = status == 403 ? ["Retry-After": "10"] : [:]
            let response = try XCTUnwrap(HTTPURLResponse(
                url: url, statusCode: status, httpVersion: nil, headerFields: headers
            ))
            do {
                try await client.validate(response: response, data: body, endpointPath: path)
                XCTFail("Expected refusal")
            } catch let refusal as ArticleReadRefusal {
                XCTAssertTrue([403, 422].contains(status))
                XCTAssertEqual(refusal.userMessage, "Update your plan.")
                XCTAssertFalse(refusal.staffMfaRequired)
                XCTAssertEqual(refusal.retryAt, now.addingTimeInterval(status == 403 ? 10 : 40))
            } catch let limit as ArticleReadRateLimit {
                XCTAssertEqual(status, 429)
                XCTAssertEqual(limit.retryAt, now.addingTimeInterval(40))
            } catch let error as VouchaError {
                if case .unauthorized = error { XCTAssertEqual(status, 401) }
                else { XCTAssertEqual(error.apiStatusCode, 500) }
            }
        }
    }
}
