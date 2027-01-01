import Foundation
#if canImport(FoundationNetworking)
    import FoundationNetworking
#endif
@testable import VouchaAPI
import XCTest

final class FollowerDistributionRetryTests: XCTestCase {
    func testRetryDeadlineAcceptsFutureHTTPDateAndPositiveWholeSeconds() throws {
        let now = Date(timeIntervalSince1970: 1_767_225_600)
        let url = try XCTUnwrap(URL(string: "https://voucha.test/api/v1/posts/p/shares"))
        for (value, seconds) in [
            ("Thu, 01 Jan 2026 00:00:11 GMT", 11), ("12", 12), ("0", 0),
            ("Tue, 01 Jan 2026 00:00:11 GMT", 0), ("+7", 0), ("0.5", 0)
        ] {
            let response = try XCTUnwrap(HTTPURLResponse(
                url: url, statusCode: 429, httpVersion: nil, headerFields: ["Retry-After": value]
            ))
            XCTAssertEqual(
                response.retryDeadline { now }, seconds > 0 ? now.addingTimeInterval(TimeInterval(seconds)) : nil, value
            )
        }
    }
}
