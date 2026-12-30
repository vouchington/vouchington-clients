import Foundation
import ViewInspector
@testable import VouchaFeatures
import VouchaLocalization
import VouchaTestSupport
import XCTest

extension MFAChallengeViewModelTests {
    func testCodeAndBothPasskeyStepsRenderDeadlineAndKeepTheChallenge() async throws {
        let base = "/api/v1/auth/mfa/passkeys/authentication/"
        let code = "/api/v1/auth/mfa/totp/verification"
        let now = Date(timeIntervalSince1970: 1_767_225_600)
        for path in [code, base + "options", base + "verification"] {
            CannedFeedURLProtocol.reset()
            let model = makeViewModel(now: now)
            let view = MFAChallengeView(viewModel: model) {}
            model.code = "123456"
            model.passkeyProvider = { TestAssertion() }
            CannedFeedURLProtocol.handlers[base + "options"] = (
                ApiFixtureLoader.data("native.auth.mfa.passkeys.options"), 200
            )
            CannedFeedURLProtocol.handlers[path] = (Data(), 429)
            let delay = path == base + "verification" ? "Thu, 01 Jan 2026 00:01:15 GMT" : "75"
            CannedFeedURLProtocol.setResponseHeaders(["Retry-After": delay], path: path)
            if path == code {
                await model.submitCode()
            } else {
                try view.inspect().find(button: "Use a Passkey").tap()
                await model.passkeyTask?.value
            }
            let deadline = now.addingTimeInterval(75)
            let message = UiMessages.string(.sharedRateLimitRetryLater, locale: .current)
            let date = UiMessages.string(UiMessage(.nativeSwiftRouteSurfaceDateValue, dateParameters: [
                "date": .init(deadline, dateStyle: .numeric, timeStyle: .standard)
            ]), locale: .current)
            _ = try view.inspect().find(text: message + " " + date)
            XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 1)
            XCTAssertEqual(model.code, "123456")
            XCTAssertFalse(model.isLoading)
            XCTAssertFalse(model.didSucceed)

            CannedFeedURLProtocol.handlers[code] = (Data(#"{"message":"raw"}"#.utf8), 429)
            CannedFeedURLProtocol.setResponseHeaders(["Retry-After": "not-a-date"], path: code)
            await model.submitCode()
            _ = try view.inspect().find(text: message)
            XCTAssertTrue(CannedFeedURLProtocol.capturedRequests.allSatisfy {
                $0.body?.contains("attempt-123") == true
            })
        }
    }
}
