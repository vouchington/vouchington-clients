import Foundation
import VouchaAPI
import VouchaAuth
import VouchaCore
@testable import VouchaFeatures
import VouchaLocalization
import XCTest
#if canImport(AuthenticationServices)
    import AuthenticationServices
#endif

extension FreshAccountConfirmationTests {
    func testLinkedProofFailuresNameTheRecoveryAndKeepMethodSelection() async throws {
        let generic = UiMessageKey.extractedAuthMfaStepUnableToVerifyPleaseTryAgainB7979b96
        let cases: [(status: Int, body: String, message: UiMessageKey)] = [
            (403, #"{"code":"MFA_REAUTH_REQUIRED"}"#, .sharedReauthConfirmationChooseAnotherMethod),
            (410, #"{"code":"MFA_REAUTH_REQUIRED"}"#, .sharedReauthConfirmationExpired),
            (401, #"{"code":"MFA_REAUTH_REQUIRED"}"#, .sharedReauthConfirmationExpired),
            (403, #"{"message":"Provider account does not match"}"#, generic)
        ]
        for failure in cases {
            let fixture = try makeFixture(brokerEnabled: true)
            let broker = try XCTUnwrap(fixture.broker)
            seedFreshBroker()
            CannedFeedURLProtocol.handlers["/api/v1/auth/re-auth/providers/github/proofs"] = (
                Data(failure.body.utf8), failure.status
            )
            let waiting = Task { try await fixture.model.authorize() }
            await waitForMethods(fixture.model)
            await fixture.model.beginBroker(provider: .github) { _ in }
            XCTAssertTrue(try broker.handleIncomingURL(XCTUnwrap(URL(
                string: "voucha://auth/oauth/callback?flow_id=broker-flow&completion_token=completion"
            ))))
            await waitForAccountConfirmationState { broker.result != nil }
            await fixture.model.consumeBrokerResult(broker.result)

            XCTAssertEqual(fixture.model.errorMessage, UiMessage(failure.message), "status \(failure.status)")
            XCTAssertTrue(fixture.model.isPresented)
            XCTAssertNotNil(fixture.model.methods)
            XCTAssertNil(fixture.model.brokerFlowID)
            XCTAssertTrue(broker.canStartAuthorization)
            fixture.model.cancel()
            _ = await waiting.result
        }
    }

    func testBrokerAuthorizationThatExpiredAsksToConfirmAgain() async throws {
        let fixture = try makeFixture(brokerEnabled: true)
        seedFreshBroker()
        let waiting = Task { try await fixture.model.authorize() }
        await waitForMethods(fixture.model)
        await fixture.model.beginBroker(provider: .github) { _ in }
        await fixture.model.consumeBrokerResult(.expired(provider: .github, purpose: .reauthenticate))
        XCTAssertEqual(fixture.model.errorMessage, UiMessage(.sharedReauthConfirmationExpired))
        XCTAssertNil(fixture.model.brokerFlowID)
        fixture.model.cancel()
        _ = await waiting.result
    }

    func testDismissedProviderSheetSaysCanceledButNetworkCancelDoesNot() async throws {
        let cases: [(failure: any Error, message: UiMessageKey)] = [
            (CancellationError(), .sharedReauthConfirmationCanceled),
            (URLError(.cancelled), .extractedAuthMfaStepUnableToVerifyPleaseTryAgainB7979b96)
        ]
        for dismissal in cases {
            let fixture = try makeFixture(google: FreshGoogleAssertionSpy(failure: dismissal.failure))
            CannedFeedURLProtocol.handlers["/api/v1/auth/re-auth/methods"] = (
                Data(#"{"has_email":false,"has_passkey":false,"has_totp":false,"providers":["google"]}"#.utf8), 200
            )
            CannedFeedURLProtocol.handlers["/api/v1/auth/re-auth/providers/google/challenges"] = (
                Data(#"{"flow_id":"flow","nonce":"nonce","expires_at":"2027-01-01T00:00:00Z"}"#.utf8), 200
            )
            let waiting = Task { try await fixture.model.authorize() }
            await waitForMethods(fixture.model)
            await fixture.model.verifyGoogle()
            XCTAssertEqual(fixture.model.errorMessage, UiMessage(dismissal.message))
            XCTAssertTrue(fixture.model.isPresented)
            XCTAssertFalse(fixture.model.isWorking)
            XCTAssertFalse(paths.contains("/api/v1/auth/re-auth/providers/google/verification"))
            fixture.model.cancel()
            _ = await waiting.result
        }
    }

    #if canImport(AuthenticationServices)
        func testAppleSheetCancelSaysCanceledAndOtherFailuresStayGeneric() throws {
            let fixture = try makeFixture()
            fixture.model.appleAuthorizationFailed(ASAuthorizationError(.canceled))
            XCTAssertEqual(fixture.model.errorMessage, UiMessage(.sharedReauthConfirmationCanceled))
            fixture.model.appleAuthorizationFailed(URLError(.cancelled))
            XCTAssertEqual(
                fixture.model.errorMessage, UiMessage(.extractedAuthMfaStepUnableToVerifyPleaseTryAgainB7979b96)
            )
            XCTAssertNil(fixture.model.appleChallenge)
        }
    #endif
}
