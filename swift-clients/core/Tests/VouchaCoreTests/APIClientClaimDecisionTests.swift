import Foundation
@testable import VouchaAPI
import VouchaAuth
import VouchaCore
import XCTest

final class APIClientClaimDecisionTests: XCTestCase {
    override func tearDown() {
        CapturingURLProtocol.responseData = Data("{}".utf8)
        CapturingURLProtocol.responseStatusCode = 200
        CapturingURLProtocol.responseHeaders = ["Content-Type": "application/json"]
        super.tearDown()
    }

    func testClaimDecisionCarriesOnlyValidRetryDelaysAndLeavesOtherLookupsAlone() async throws {
        let clock = Date(timeIntervalSince1970: 100)
        let client = try APIClient(
            config: AppConfig(baseURL: XCTUnwrap(URL(string: "http://localhost:2999")), turnstileSiteKey: "test"),
            cookieStorage: IsolatedHTTPCookieStorage.make(), protocolClasses: [CapturingURLProtocol.self],
            now: { clock }
        )
        CapturingURLProtocol.responseData = Data("{}".utf8)
        CapturingURLProtocol.responseStatusCode = 429
        for value in ["75", "0", "-1", "invalid"] {
            CapturingURLProtocol.responseHeaders = ["Retry-After": value]
            do {
                let _: EmptyResponse = try await client.claimDecisionPage(topicId: "example", after: nil)
                XCTFail("Expected a rate limit")
            } catch let failure as ClaimDecisionRateLimit {
                XCTAssertEqual(failure.retryAt, value == "75" ? clock.addingTimeInterval(75) : nil)
            }
        }
        do {
            let _: EmptyResponse = try await client.send(.topicClaims(idOrSlug: "example"))
            XCTFail("Expected the standard API error")
        } catch let error as VouchaError {
            guard case .api(429, _) = error else { return XCTFail("Unexpected claim list error") }
        }
        CapturingURLProtocol.responseStatusCode = 200
        let _: EmptyResponse = try await client.claimDecisionPage(topicId: "example", after: "next")
        let url = try XCTUnwrap(CapturingURLProtocol.lastRequestURL)
        XCTAssertTrue(url.query?.contains("mine_only=true") == true)
        XCTAssertTrue(url.query?.contains("after=next") == true)
    }
}
