import Foundation
import ViewInspector
import VouchaAPI
import VouchaAuth
import VouchaCore
@testable import VouchaFeatures
import XCTest

@MainActor
final class EmailOTPViewModelResendTests: XCTestCase {
    private let path = "/api/v1/auth/native/email-address/tokens"
    private var now = Date(timeIntervalSince1970: 1_000)

    override func setUp() {
        super.setUp()
        CannedFeedURLProtocol.reset()
    }

    func testSuccessDisablesResendUntilTheServerDeadline() async throws {
        CannedFeedURLProtocol.handlers[path] = (ApiFixtureLoader.data("native.auth.email-address.tokens"), 200)
        let viewModel = makeViewModel()

        await viewModel.requestCode()

        XCTAssertEqual(viewModel.step, .enterCode)
        XCTAssertNil(viewModel.turnstileToken, "A resend needs a fresh bot check")
        viewModel.turnstileToken = "fresh-token"
        XCTAssertFalse(viewModel.canRequestCode)
        XCTAssertFalse(viewModel.codeWasRecentlySent)
        let sut = EmailOTPCodeStep(viewModel: viewModel, showingTurnstile: .constant(false))
        XCTAssertTrue(try sut.inspect().find(button: "Resend in 60s").isDisabled())

        await viewModel.requestCode()
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 1)

        now = now.addingTimeInterval(60)
        viewModel.refreshResendCountdown()
        XCTAssertTrue(viewModel.canRequestCode)
        XCTAssertFalse(try sut.inspect().find(button: "Resend").isDisabled())
    }

    func testRecentlySentOpensCodeEntryWithTheRetryAfterCountdown() async throws {
        CannedFeedURLProtocol.handlers[path] = (
            ApiFixtureLoader.data("native.auth.email-address.tokens.recently-sent"), 429
        )
        CannedFeedURLProtocol.setResponseHeaders(["Retry-After": "25"], path: path)
        let viewModel = makeViewModel()

        await viewModel.requestCode()

        XCTAssertEqual(viewModel.step, .enterCode)
        XCTAssertNil(viewModel.errorMessage)
        XCTAssertEqual(viewModel.resendSecondsRemaining, 25)
        let sut = EmailOTPCodeStep(viewModel: viewModel, showingTurnstile: .constant(false))
        XCTAssertNoThrow(try sut.inspect().find(text: "A code was already sent to your email. Enter it below."))
    }

    func testOtherRateLimitKeepsTheErrorAndStartsNoCountdown() async {
        CannedFeedURLProtocol.handlers[path] = (Data(#"{"message":"Slow down"}"#.utf8), 429)
        CannedFeedURLProtocol.setResponseHeaders(["Retry-After": "25"], path: path)
        let viewModel = makeViewModel()

        await viewModel.requestCode()

        XCTAssertEqual(viewModel.step, .enterEmail)
        XCTAssertEqual(uiEnglish(viewModel.errorMessage), "Slow down")
        XCTAssertEqual(viewModel.resendSecondsRemaining, 0)
        XCTAssertTrue(viewModel.canRequestCode)
    }

    func testCountdownDoesNotHoldAnotherAddress() async {
        CannedFeedURLProtocol.handlers[path] = (ApiFixtureLoader.data("native.auth.email-address.tokens"), 200)
        let viewModel = makeViewModel()
        await viewModel.requestCode()

        viewModel.email = "grace@example.test"

        XCTAssertEqual(viewModel.resendSecondsRemaining, 0)
        viewModel.turnstileToken = "fresh-token"
        XCTAssertTrue(viewModel.canRequestCode)
    }

    func testSecondTapWhileInFlightSendsOneRequest() async {
        CannedFeedURLProtocol.handlers[path] = (ApiFixtureLoader.data("native.auth.email-address.tokens"), 200)
        CannedFeedURLProtocol.suspendResponse(path: path)
        let viewModel = makeViewModel()

        let first = Task { await viewModel.requestCode() }
        let suspended = await CannedFeedURLProtocol.waitForSuspendedResponse(path: path)
        XCTAssertTrue(suspended)
        XCTAssertFalse(viewModel.canRequestCode)
        await viewModel.requestCode()
        CannedFeedURLProtocol.releaseResponse(path: path)
        await first.value

        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 1)
    }

    private func makeViewModel() -> EmailOTPViewModel {
        let client = APIClient(
            config: AppConfig(baseURL: URL(string: "http://localhost:2999")!, turnstileSiteKey: "test-site-key"),
            cookieStorage: HTTPCookieStorage(),
            protocolClasses: [CannedFeedURLProtocol.self]
        )
        return EmailOTPViewModel(
            signInService: SignInService(client: client, sessionManager: SessionManager(client: client)),
            initialEmail: "ada@example.test",
            initialTurnstileToken: "token",
            now: { self.now }
        )
    }
}
