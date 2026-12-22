import Foundation
#if !canImport(Darwin)
    import FoundationNetworking
#endif
@testable import VouchaAndroid
import VouchaCore
import VouchaTestSupport
import XCTest

final class AndroidEmailCodeResendTests: XCTestCase {
    @MainActor
    func testRecentlySentOpensCodeEntryAndHoldsResendUntilTheDeadline() async throws {
        AndroidAuthURLProtocol.resetRequests()
        defer { AndroidAuthURLProtocol.resetRequests() }
        let path = "api-fixtures/v1/responses/native.auth.email-address.tokens.recently-sent.json"
        let root = try ContractRoot.url(requiredPaths: [path])
        try AndroidAuthURLProtocol.setOTPReply(
            Data(contentsOf: ContractRoot.requiredURL(path, root: root)),
            retryAfter: "25"
        )
        AndroidAuthURLProtocol.setOTPStatusCode(429)
        var now = Date(timeIntervalSince1970: 1_000)
        let account = try AndroidAccount(
            config: AppConfig(baseURL: XCTUnwrap(URL(string: "https://voucha.ai"))),
            cookieStorage: AndroidSessionCookieStorage(secrets: MemorySecrets()),
            protocolClasses: [AndroidAuthURLProtocol.self],
            now: { now }
        )
        account.email = "person@example.com"
        account.turnstileToken = "single-use-token"

        await account.requestOTP()

        XCTAssertTrue(account.otpRequested)
        XCTAssertTrue(account.codeWasRecentlySent)
        XCTAssertNil(account.authError)
        XCTAssertNil(account.turnstileToken)
        XCTAssertEqual(account.resendSecondsRemaining, 25)

        account.turnstileToken = "fresh-token"
        await account.requestOTP()
        XCTAssertEqual(AndroidAuthURLProtocol.requestSnapshot().count, 1)

        now = now.addingTimeInterval(25)
        XCTAssertEqual(account.resendSecondsRemaining, 0)
        await account.requestOTP()
        XCTAssertEqual(AndroidAuthURLProtocol.requestSnapshot().count, 2)
    }
}
