import Foundation
import SwiftUI
import ViewInspector
@testable import VouchaAPI
@testable import VouchaFeatures
import VouchaLocalization
import VouchaModels
import VouchaTestSupport
import XCTest

@MainActor
final class SettingsSignInFactorTests: NativeRouteSurfaceViewModelTestCase {
    private let passkeys = "/api/v1/auth/passkeys"
    private let apps = "/api/v1/auth/totp"
    private let verify = "/api/v1/auth/totp/setup/verification"
    private let reauth = "/api/v1/auth/mfa/re-auth/totp/verification"

    private func settings() throws -> SettingsViewModel {
        let owner = try APIClient.makeDecoder().decode(
            SettingsIdentityResponse.self, from: PrivateUserTestFixture.identityEnvelope()
        )
        let model = try SettingsViewModel(client: makeFreshAccountSettingsTestClient())
        model.apply(identity: owner.identity)
        CannedFeedURLProtocol.handlers[passkeys] = (ApiFixtureLoader.data("native.auth.passkeys.list"), 200)
        CannedFeedURLProtocol.handlers[apps] = (ApiFixtureLoader.data("native.auth.totp.list"), 200)
        CannedFeedURLProtocol.requestHandlers["POST \(apps)"] = (ApiFixtureLoader.data("native.auth.totp.setup"), 200)
        CannedFeedURLProtocol.handlers[verify] = (ApiFixtureLoader.data("native.auth.totp.verify"), 200)
        return model
    }

    private func post(_ path: String) throws -> [String: String] {
        let request = try XCTUnwrap(CannedFeedURLProtocol.capturedRequests
            .first { $0.method == "POST" && $0.url.path == path })
        return try JSONDecoder().decode([String: String].self, from: Data(XCTUnwrap(request.body).utf8))
    }

    private func start(_ factors: SignInFactorSettings) async {
        factors.editing = true
        factors.name = " Fixture "
        await confirmAccountChange(factors.confirmation) { await factors.startSetup() }
    }

    func testEnrollmentRequiresSeparateProofBeforeAcceptingCodeAndDiscardsSecrets() async throws {
        let factors = try XCTUnwrap(settings().signInFactors)
        await start(factors)
        XCTAssertEqual(try post(apps), ["name": "Fixture", "re_auth_token": "fresh-settings-proof"])
        let id = try XCTUnwrap(factors.setup?.authenticator.id)
        factors.code = "123456"
        await factors.verifySetup()
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(verify), 0)
        CannedFeedURLProtocol.handlers[reauth] = (Data(#"{"re_auth_token":"second-proof"}"#.utf8), 200)
        await confirmAccountChange(factors.confirmation) { await factors.confirmSetup() }
        factors.code = "１２３４５６"
        XCTAssertFalse(factors.canVerify)
        factors.code = "123456"
        XCTAssertTrue(factors.canVerify)
        await factors.verifySetup()
        await factors.verifySetup()

        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(verify), 1)
        XCTAssertEqual(try post(verify), ["authenticator_id": id, "code": "123456", "re_auth_token": "second-proof"])
        XCTAssertEqual(factors[.authenticator].items.map(\.id), [id])
        XCTAssertEqual(factors.message, .extractedMyTotpManagerAuthenticatorAddedSuccessfully960de9d4)
        XCTAssertNil(factors.verificationProof)
        XCTAssertNil(factors.setup)
        XCTAssertTrue(factors.code.isEmpty)
        XCTAssertTrue(factors.name.isEmpty)
    }

    func testEachDeletionSendsFreshProofAndRemovesOnlyItsOwnRow() async throws {
        let factors = try XCTUnwrap(settings().signInFactors)
        await factors.load()
        XCTAssertEqual(factors[.passkey].items.first?.name, "Device")
        XCTAssertEqual(factors[.authenticator].items.first?.name, "Fixture")
        for kind: SignInFactorKind in [.passkey, .authenticator] {
            let id = try XCTUnwrap(factors[kind].items.first?.id)
            let path = (kind == .passkey ? passkeys : apps) + "/" + id
            CannedFeedURLProtocol.handlers[path] = (Data(), 204)
            await confirmAccountChange(factors.confirmation) { await factors.remove(kind, id: id) }

            let request = try XCTUnwrap(CannedFeedURLProtocol.capturedRequests.first { $0.url.path == path })
            XCTAssertEqual(request.method, "DELETE")
            XCTAssertTrue(try XCTUnwrap(request.body).contains(#""re_auth_token":"fresh-settings-proof""#))
            XCTAssertTrue(factors[kind].items.isEmpty)
        }
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(reauth), 2)
    }

    func testRefusalAndStaffProtectionKeepTheMethodAndExplainWhy() async throws {
        let factors = try XCTUnwrap(settings().signInFactors)
        await factors.load()
        let id = try XCTUnwrap(factors[.authenticator].items.first?.id)
        let cases: [(String, UiMessageKey)] = [
            ("native.auth.totp.remove.refused", .sharedReauthConfirmationExpired),
            ("native.auth.totp.remove.staff", .sharedSignInMethodRemovalStaffMfa)
        ]
        for (fixture, key) in cases {
            CannedFeedURLProtocol.handlers["\(apps)/\(id)"] = (ApiFixtureLoader.data(fixture), 403)
            await confirmAccountChange(factors.confirmation) { await factors.remove(.authenticator, id: id) }
            XCTAssertEqual(factors.message, key)
            XCTAssertEqual(factors[.authenticator].items.map(\.id), [id])
            XCTAssertFalse(factors.busy)
            let view = SignInFactorSection(model: factors).environment(\.locale, Locale(identifier: "en"))
            XCTAssertNoThrow(try view.inspect().find(text: UiMessages.string(key, locale: .english)))
        }
    }

    func testCancelledConfirmationDoesNotStartSetup() async throws {
        let factors = try XCTUnwrap(settings().signInFactors)
        factors.editing = true
        let request = Task { await factors.startSetup() }
        await waitForAccountConfirmationState { factors.confirmation.isPresented }
        factors.confirmation.cancel()
        await request.value
        XCTAssertNil(factors.setup)
        XCTAssertNil(factors.message)
        XCTAssertFalse(factors.busy)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(apps), 0)
    }

    func testReloadClearsEnrollmentAndCancelsPendingProof() async throws {
        let owner = try settings()
        let factors = try XCTUnwrap(owner.signInFactors)
        await start(factors)
        XCTAssertNotNil(factors.setup)
        let request = Task { await factors.confirmSetup() }
        await waitForAccountConfirmationState { factors.confirmation.isPresented }
        _ = owner.beginSettingsLoad()
        await request.value
        XCTAssertFalse(factors.confirmation.isPresented)
        XCTAssertNil(factors.setup)
        XCTAssertFalse(factors.isCurrent)
        XCTAssertNil(owner.signInFactors)
    }

    func testDelayedSetupCannotRestoreKeyAfterSessionFence() async throws {
        let owner = try settings()
        let factors = try XCTUnwrap(owner.signInFactors)
        factors.editing = true
        CannedFeedURLProtocol.suspendResponse(path: apps)
        let request = await startConfirmed(owner) { await factors.startSetup() }
        let waiting = await CannedFeedURLProtocol.waitForSuspendedResponse(path: apps)
        XCTAssertTrue(waiting)
        factors.client.fenceSessionRequests()
        CannedFeedURLProtocol.releaseResponse(path: apps)
        await request.value
        XCTAssertNil(factors.setup)
        XCTAssertFalse(factors.isCurrent)
        XCTAssertFalse(factors.busy)
    }

    func testRefusedVerificationDiscardsCodeAndRequiresAnotherConfirmation() async throws {
        let factors = try XCTUnwrap(settings().signInFactors)
        await start(factors)
        await confirmAccountChange(factors.confirmation) { await factors.confirmSetup() }
        CannedFeedURLProtocol.handlers[verify] = (ApiFixtureLoader.data("native.auth.totp.remove.refused"), 403)
        factors.code = "123456"
        await factors.verifySetup()
        XCTAssertEqual(factors.message, .sharedReauthConfirmationExpired)
        XCTAssertTrue(factors.code.isEmpty)
        XCTAssertNil(factors.verificationProof)
        XCTAssertNotNil(factors.setup)
        factors.code = "123456"
        await factors.verifySetup()
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(verify), 1)
        factors.dismiss()
        XCTAssertNil(factors.setup)
        XCTAssertTrue(factors.code.isEmpty)
    }

    func testOversizedNameIsRejectedBeforeConfirmation() async throws {
        let model = try XCTUnwrap(settings().signInFactors)
        model.editing = true
        model.name = String(repeating: "a", count: 101)
        await model.startSetup()
        XCTAssertEqual(model.message, .extractedMyTotpManagerFailedToStartSetup7f474813)
        XCTAssertFalse(model.confirmation.isPresented)
        XCTAssertFalse(CannedFeedURLProtocol.hasCapturedRequest(path: apps))
    }

    func testSessionSwitchInvalidatesAnAlreadyConfirmedVerification() async throws {
        let model = try XCTUnwrap(settings().signInFactors)
        await start(model)
        await confirmAccountChange(model.confirmation) { await model.confirmSetup() }
        model.code = "123456"
        XCTAssertTrue(model.canVerify)
        model.client.fenceSessionRequests()
        await model.verifySetup()
        XCTAssertFalse(CannedFeedURLProtocol.hasCapturedRequest(path: verify))
        XCTAssertNil(model.setup)
        XCTAssertNil(model.verificationProof)
        XCTAssertTrue(model.code.isEmpty)
    }

    private var existingAppPage: Data {
        Data("""
        {"results":[{"id":"previous","name":"Previous","created_at":"2026-01-01T00:00:00Z"}],
         "page_info":{"has_next_page":true,"end_cursor":"older"}}
        """.utf8)
    }

    private func readyToVerify() async throws -> SignInFactorSettings {
        let model = try XCTUnwrap(settings().signInFactors)
        await start(model)
        await confirmAccountChange(model.confirmation) { await model.confirmSetup() }
        model.code = "123456"
        return model
    }

    func testEnrollmentRetriesFailedInitialPageAndPreservesOtherAuthenticators() async throws {
        let model = try await readyToVerify()
        CannedFeedURLProtocol.handlers[apps] = (Data("{}".utf8), 500)
        await model.loadMore(.authenticator)
        XCTAssertNotNil(model[.authenticator].lastError)
        CannedFeedURLProtocol.handlers[apps] = (existingAppPage, 200)

        await model.verifySetup()

        XCTAssertEqual(model[.authenticator].items.map(\.name), ["Fixture", "Previous"])
        XCTAssertEqual(model[.authenticator].endCursor, "older")
        XCTAssertTrue(model[.authenticator].hasMore)
        XCTAssertNil(model[.authenticator].lastError)
    }

    func testEnrollmentPreservesLoadedContinuationWithoutFetchingAgain() async throws {
        let model = try await readyToVerify()
        CannedFeedURLProtocol.handlers[apps] = (existingAppPage, 200)
        await model.loadMore(.authenticator)

        await model.verifySetup()

        let reads = CannedFeedURLProtocol.capturedRequests.filter { $0.method == "GET" && $0.url.path == apps }
        XCTAssertEqual(reads.count, 1)
        XCTAssertEqual(model[.authenticator].items.map(\.name), ["Fixture", "Previous"])
        XCTAssertEqual(model[.authenticator].endCursor, "older")
    }

    func testRemovalAfterFailedEnrollmentRefreshRecoversInitialPage() async throws {
        let model = try await readyToVerify()
        CannedFeedURLProtocol.handlers[apps] = (Data("{}".utf8), 500)
        await model.verifySetup()
        let id = try XCTUnwrap(model[.authenticator].items.first?.id)
        XCTAssertNotNil(model[.authenticator].lastError)
        CannedFeedURLProtocol.handlers[apps] = (existingAppPage, 200)
        CannedFeedURLProtocol.handlers["\(apps)/\(id)"] = (Data(), 204)

        await confirmAccountChange(model.confirmation) { await model.remove(.authenticator, id: id) }

        XCTAssertEqual(model[.authenticator].items.map(\.name), ["Previous"])
        XCTAssertEqual(model[.authenticator].endCursor, "older")
    }

    func testEnrollmentRestartsPendingFirstPageAndIgnoresItsStaleCompletion() async throws {
        let model = try await readyToVerify()
        CannedFeedURLProtocol.suspendResponse(path: apps)
        let first = Task { await model.loadMore(.authenticator) }
        let pending = await CannedFeedURLProtocol.waitForSuspendedResponse(path: apps)
        XCTAssertTrue(pending)
        CannedFeedURLProtocol.handlers[apps] = (existingAppPage, 200)

        let verification = Task { await model.verifySetup() }
        let restarted = await CannedFeedURLProtocol.waitForSuspendedResponse(
            path: apps, minimumCount: 2, timeout: .seconds(5)
        )
        XCTAssertTrue(restarted)
        if restarted {
            CannedFeedURLProtocol.releaseNewestResponse(path: apps)
            await verification.value
        }
        CannedFeedURLProtocol.releaseResponse(path: apps)
        await first.value
        await verification.value

        XCTAssertEqual(model[.authenticator].items.map(\.name), ["Fixture", "Previous"])
        XCTAssertEqual(model[.authenticator].endCursor, "older")
        XCTAssertNil(model.setup)
    }
}
