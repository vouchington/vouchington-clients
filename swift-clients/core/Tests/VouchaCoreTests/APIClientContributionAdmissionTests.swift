import Foundation
@testable import VouchaAPI
@testable import VouchaAuth
@testable import VouchaCore
import XCTest

final class APIClientContributionAdmissionTests: XCTestCase {
    override func tearDown() {
        CapturingURLProtocol.responseData = Data("{}".utf8)
        CapturingURLProtocol.responseStatusCode = 200
        CapturingURLProtocol.responseHeaders = ["Content-Type": "application/json"]
        super.tearDown()
    }

    func testAdmissionFailuresPreserveStatusCodeBodyCodeAndRetryAfter() async throws {
        for (status, code, retryAfter) in [
            (409, "IDEMPOTENCY_KEY_REUSED", "3"),
            (429, "CONTRIBUTION_QUOTA_EXCEEDED", "17")
        ] {
            let body = Data("{\"code\":\"\(code)\"}".utf8)
            CapturingURLProtocol.responseData = body
            CapturingURLProtocol.responseStatusCode = status
            CapturingURLProtocol.responseHeaders = ["Content-Type": "application/json", "Retry-After": retryAfter]
            let client = try APIClient(
                config: AppConfig(
                    baseURL: XCTUnwrap(URL(string: "http://localhost:2999")),
                    turnstileSiteKey: "test"
                ),
                cookieStorage: IsolatedHTTPCookieStorage.make(), protocolClasses: [CapturingURLProtocol.self]
            )

            do {
                let _: EmptyResponse = try await client.send(.init(.POST, path: "/admission"))
                XCTFail("Expected admission failure")
            } catch let failure as ContributionAdmissionFailure {
                XCTAssertEqual(failure.statusCode, status)
                XCTAssertEqual(failure.code, code)
                XCTAssertEqual(failure.responseBody, body)
                XCTAssertEqual(failure.retryAfter, TimeInterval(retryAfter))
            } catch { XCTFail("Unexpected failure: \(error)") }
        }
    }

    func testNestedAdmissionErrorCodeMapsToContributionAdmissionFailure() async throws {
        let body = Data(#"{"error":{"code":"CONTRIBUTION_QUOTA_EXCEEDED"}}"#.utf8)
        CapturingURLProtocol.responseData = body
        CapturingURLProtocol.responseStatusCode = 429
        CapturingURLProtocol.responseHeaders = ["Content-Type": "application/json", "Retry-After": "17"]
        let client = try APIClient(
            config: AppConfig(
                baseURL: XCTUnwrap(URL(string: "http://localhost:2999")),
                turnstileSiteKey: "test"
            ),
            cookieStorage: IsolatedHTTPCookieStorage.make(), protocolClasses: [CapturingURLProtocol.self]
        )

        do {
            let _: EmptyResponse = try await client.send(.init(.POST, path: "/admission"))
            XCTFail("Expected admission failure")
        } catch let failure as ContributionAdmissionFailure {
            XCTAssertEqual(failure.statusCode, 429)
            XCTAssertEqual(failure.code, "CONTRIBUTION_QUOTA_EXCEEDED")
            XCTAssertEqual(failure.responseBody, body)
            XCTAssertEqual(failure.retryAfter, 17)
        } catch {
            XCTFail("Unexpected failure: \(error)")
        }
    }

    func testRatingQuotaReadsTheDelayOnlyFromMatchingAdmissionErrors() throws {
        let code = "CONTRIBUTION_QUOTA_EXCEEDED"
        let body = #"{"code":"CONTRIBUTION_QUOTA_EXCEEDED","retry_after_seconds":420}"#
        for json in [body, #"{"error":\#(body)}"#] {
            let data = Data(json.utf8)
            let failure = ContributionAdmissionFailure(
                statusCode: 429, code: code, responseBody: data, retryAfter: 15
            )
            XCTAssertEqual(try XCTUnwrap(failure.postingLimit).retryAfterSeconds, 420)
            XCTAssertNil(ContributionAdmissionFailure(
                statusCode: 409, code: code, responseBody: data, retryAfter: 15
            ).postingLimit)
            XCTAssertNil(ContributionAdmissionFailure(
                statusCode: 429, code: "POSTING_COOLDOWN", responseBody: data, retryAfter: 15
            ).postingLimit)
        }
    }

    func testContributionStatusDecodesTheRequestedActionLimit() async throws {
        CapturingURLProtocol.responseData = Data("""
        {"admission":{"allowed":true},"contribution_status":{"allowed":true},"daily_quota":{"limit":10,"used":2},"action_limit":{"action":"story_discussion","allowed":false,"daily_window":{"limit":3,"used":3,"window_seconds":86400},"short_window":{"limit":1,"used":1,"window_seconds":60},"tier":"new"}}
        """.utf8)
        let client = try APIClient(
            config: AppConfig(baseURL: XCTUnwrap(URL(string: "http://localhost:2999")), turnstileSiteKey: "test"),
            cookieStorage: IsolatedHTTPCookieStorage.make(), protocolClasses: [CapturingURLProtocol.self]
        )

        let response = try await client.contributionStatus(action: "story_discussion")

        XCTAssertEqual(CapturingURLProtocol.lastRequestURL?.query, "action=story_discussion")
        XCTAssertEqual(response.actionLimit?.action, "story_discussion")
        XCTAssertFalse(response.actionLimit?.allowed ?? true)
        XCTAssertEqual(response.actionLimit?.dailyWindow.used, 3)
        XCTAssertEqual(response.actionLimit?.shortWindow.windowSeconds, 60)
    }
}
