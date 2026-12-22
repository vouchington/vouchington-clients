import Foundation
#if !canImport(Darwin)
    import FoundationNetworking
#endif
@testable import VouchaAPI
@testable import VouchaAuth
@testable import VouchaCore
import XCTest

/// Serves one canned status, body and header set, so the `Retry-After` header can be asserted.
private final class EmailCodeURLProtocol: URLProtocol {
    struct Reply {
        var status = 200
        var body = Data()
        var headers: [String: String] = [:]
    }

    private static let lock = NSLock()
    private static var storedReply = Reply()

    static var reply: Reply {
        get { lock.withLock { storedReply } }
        set { lock.withLock { storedReply = newValue } }
    }

    override class func canInit(with _: URLRequest) -> Bool {
        true
    }

    override class func canonicalRequest(for request: URLRequest) -> URLRequest {
        request
    }

    override func startLoading() {
        let reply = Self.reply
        let response = HTTPURLResponse(
            url: request.url!,
            statusCode: reply.status,
            httpVersion: "HTTP/1.1",
            headerFields: reply.headers
        )!
        client?.urlProtocol(self, didReceive: response, cacheStoragePolicy: .notAllowed)
        client?.urlProtocol(self, didLoad: reply.body)
        client?.urlProtocolDidFinishLoading(self)
    }

    override func stopLoading() {}
}

@MainActor
final class EmailCodeResendTests: XCTestCase {
    private typealias Send = () async throws -> EmailCodeSendResult

    private func makeSends() throws -> [(fixture: String, send: Send)] {
        let client = try APIClient(
            config: AppConfig(
                baseURL: XCTUnwrap(URL(string: "http://localhost:2999")),
                turnstileSiteKey: "test-site-key"
            ),
            cookieStorage: IsolatedHTTPCookieStorage.make(),
            protocolClasses: [EmailCodeURLProtocol.self]
        )
        let signIn = SignInService(client: client, sessionManager: SessionManager(client: client))
        let confirmation = FreshAccountConfirmationService(client: client)
        return [
            ("native.auth.email-address.tokens", {
                try await signIn.requestEmailOTP(email: "fixture@example.test", turnstileToken: "token")
            }),
            ("native.auth.re-auth.email.tokens", { try await confirmation.sendEmail() })
        ]
    }

    func testSuccessReportsTheServerResendInterval() async throws {
        for (fixture, send) in try makeSends() {
            EmailCodeURLProtocol.reply = .init(body: ApiFixtureLoader.data(fixture))

            let result = try await send()

            XCTAssertEqual(result, EmailCodeSendResult(resendAfterSeconds: 60), fixture)
        }
    }

    func testMissingResendIntervalMeansNoWait() async throws {
        for (fixture, send) in try makeSends() {
            EmailCodeURLProtocol.reply = .init(body: Data(#"{"email_address":"fixture@example.test"}"#.utf8))

            let result = try await send()

            XCTAssertNil(result.resendAfterSeconds, fixture)
        }
    }

    func testRecentlySentIsAnOutcomeThatCarriesRetryAfter() async throws {
        for (fixture, send) in try makeSends() {
            let body = ApiFixtureLoader.data("\(fixture).recently-sent")
            for (header, expected) in [("42", 42), (nil, nil), ("soon", nil)] as [(String?, Int?)] {
                EmailCodeURLProtocol.reply = .init(
                    status: 429, body: body, headers: header.map { ["Retry-After": $0] } ?? [:]
                )

                let result = try await send()

                XCTAssertEqual(
                    result,
                    EmailCodeSendResult(resendAfterSeconds: expected, recentlySent: true),
                    "\(fixture) \(header ?? "no header")"
                )
            }
        }
    }

    func testOtherRateLimitsStillThrow() async throws {
        for (fixture, send) in try makeSends() {
            EmailCodeURLProtocol.reply = .init(
                status: 429,
                body: Data(#"{"code":"RATE_LIMITED","message":"email_code_recently_sent"}"#.utf8),
                headers: ["Retry-After": "42"]
            )

            do {
                _ = try await send()
                XCTFail("\(fixture) must surface an unrelated 429")
            } catch let VouchaError.apiMessage(status, code, _) {
                XCTAssertEqual(status, 429)
                XCTAssertEqual(code, "RATE_LIMITED")
            }
        }
    }

    func testCountdownFollowsTheDeadlineForOneAddress() {
        let sent = Date(timeIntervalSince1970: 1_000)
        var state = EmailCodeResendState()
        state.record(.init(resendAfterSeconds: 90), address: "Ada@example.test", now: sent)

        XCTAssertEqual(state.remainingSeconds(for: " ada@example.test ", now: sent), 90)
        XCTAssertEqual(state.remainingSeconds(for: "ada@example.test", now: sent.addingTimeInterval(88.5)), 2)
        // Time spent suspended counts, with no ticks in between.
        XCTAssertEqual(state.remainingSeconds(for: "ada@example.test", now: sent.addingTimeInterval(3_600)), 0)
        XCTAssertEqual(state.remainingSeconds(for: "ada@example.test", now: sent.addingTimeInterval(-3_600)), 90)
        XCTAssertEqual(state.remainingSeconds(for: "grace@example.test", now: sent), 0)
    }

    func testRecentlySentWithoutAWaitDoesNotLockTheAddress() {
        for seconds in [nil, 0, -5] as [Int?] {
            var state = EmailCodeResendState()
            state.record(.init(resendAfterSeconds: seconds, recentlySent: true), address: "a@b.test", now: Date())

            XCTAssertEqual(state.remainingSeconds(for: "a@b.test", now: Date()), 0)
            XCTAssertTrue(state.isRecentlySent(to: "a@b.test"))
            XCTAssertFalse(state.isRecentlySent(to: "other@b.test"))
        }
    }

    func testAbsurdWaitIsBounded() {
        let now = Date()
        var state = EmailCodeResendState()
        state.record(.init(resendAfterSeconds: .max), address: "a@b.test", now: now)

        XCTAssertEqual(state.remainingSeconds(for: "a@b.test", now: now), 86_400)
    }
}
