import Foundation
import ViewInspector
@testable import VouchaFeatures
import XCTest

extension FreshAccountConfirmationTests {
    private var sendPath: String {
        "/api/v1/auth/mfa/re-auth/email/tokens"
    }

    func testReAuthSuccessDisablesResendUntilTheServerDeadline() async throws {
        var now = Date(timeIntervalSince1970: 1_000)
        let fixture = try makeFixture(now: { now })
        CannedFeedURLProtocol.handlers[sendPath] = (
            ApiFixtureLoader.data("native.auth.re-auth.email.tokens"), 200
        )
        let waiting = Task { try await fixture.model.authorize() }
        await waitForMethods(fixture.model)

        await fixture.model.sendEmail()

        XCTAssertFalse(fixture.model.canSendEmail)
        let view = FreshAccountConfirmationView(model: fixture.model)
        XCTAssertTrue(try view.inspect().find(button: "Resend in 60s").isDisabled())
        await fixture.model.sendEmail()
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(sendPath), 1)

        now = now.addingTimeInterval(60)
        fixture.model.refreshResendCountdown()
        XCTAssertTrue(fixture.model.canSendEmail)

        fixture.model.cancel()
        _ = try? await waiting.value
    }

    func testReAuthRecentlySentStaysOnCodeEntryWithTheRetryAfterCountdown() async throws {
        let fixture = try makeFixture()
        CannedFeedURLProtocol.handlers[sendPath] = (
            ApiFixtureLoader.data("native.auth.re-auth.email.tokens.recently-sent"), 429
        )
        CannedFeedURLProtocol.setResponseHeaders(["Retry-After": "25"], path: sendPath)
        let waiting = Task { try await fixture.model.authorize() }
        await waitForMethods(fixture.model)
        fixture.model.code = "ABCDE"

        await fixture.model.sendEmail()

        XCTAssertTrue(fixture.model.emailSent)
        XCTAssertNil(fixture.model.errorMessage)
        XCTAssertEqual(fixture.model.code, "ABCDE")
        XCTAssertEqual(fixture.model.resendSecondsRemaining, 25)
        let view = FreshAccountConfirmationView(model: fixture.model)
        XCTAssertNoThrow(try view.inspect().find(text: "A code was already sent to your email. Enter it below."))

        fixture.model.cancel()
        XCTAssertEqual(fixture.model.resendSecondsRemaining, 0)
        _ = try? await waiting.value
    }

    func testReAuthOtherRateLimitShowsAnErrorAndStartsNoCountdown() async throws {
        let fixture = try makeFixture()
        CannedFeedURLProtocol.handlers[sendPath] = (Data(#"{"message":"Slow down"}"#.utf8), 429)
        CannedFeedURLProtocol.setResponseHeaders(["Retry-After": "25"], path: sendPath)
        let waiting = Task { try await fixture.model.authorize() }
        await waitForMethods(fixture.model)

        await fixture.model.sendEmail()

        XCTAssertFalse(fixture.model.emailSent)
        XCTAssertNotNil(fixture.model.errorMessage)
        XCTAssertTrue(fixture.model.canSendEmail)

        fixture.model.cancel()
        _ = try? await waiting.value
    }

    func testReAuthSecondTapWhileInFlightSendsOneRequest() async throws {
        let fixture = try makeFixture()
        let waiting = Task { try await fixture.model.authorize() }
        await waitForMethods(fixture.model)
        CannedFeedURLProtocol.suspendResponse(path: sendPath)

        let first = Task { await fixture.model.sendEmail() }
        let suspended = await CannedFeedURLProtocol.waitForSuspendedResponse(path: sendPath)
        XCTAssertTrue(suspended)
        XCTAssertFalse(fixture.model.canSendEmail)
        await fixture.model.sendEmail()
        CannedFeedURLProtocol.releaseResponse(path: sendPath)
        await first.value

        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(sendPath), 1)
        fixture.model.cancel()
        _ = try? await waiting.value
    }
}
