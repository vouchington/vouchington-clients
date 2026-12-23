import Foundation
@testable import VouchaAPI
@testable import VouchaFeatures
import XCTest

@MainActor
final class SettingsViewModelAccountDeletionTests: NativeRouteSurfaceViewModelTestCase,
    CompleteSettingsResponseSeeding {
    private let deletionPath = "/api/v1/users/user-1"

    @MainActor
    private final class Logout {
        var count = 0
    }

    func testDeletionConfirmsSendsTheProofAndSignsOut() async throws {
        let (model, logout) = try await makeReadyModel()
        let confirmation = try XCTUnwrap(model.freshConfirmation)
        let running = Task { await model.deleteAccount() }
        await waitForAccountConfirmationState { confirmation.isPresented && confirmation.methods != nil }
        XCTAssertEqual(confirmation.descriptionKey, .settingsDeleteAccountReauthDescription)
        XCTAssertTrue(model.accountDeletionInFlight)
        XCTAssertEqual(deletionRequests().count, 0, "Nothing is sent before the member confirms")
        await model.deleteAccount()

        await confirmPendingAccountChange(model)
        await running.value

        XCTAssertEqual(try sentProofs(), ["fresh-settings-proof"])
        XCTAssertEqual(logout.count, 1)
        XCTAssertEqual(uiEnglish(model.statusMessage), "Account deleted")
        XCTAssertFalse(model.accountDeletionInFlight)
    }

    func testCancellingSendsNothingShowsNoErrorAndKeepsThePhrase() async throws {
        let (model, logout) = try await makeReadyModel()
        let confirmation = try XCTUnwrap(model.freshConfirmation)
        let running = Task { await model.deleteAccount() }
        await waitForAccountConfirmationState { confirmation.isPresented }
        confirmation.cancel()
        await running.value

        assertNothingWasDeleted(model, logout)
        XCTAssertEqual(model.deleteConfirmation, "delete my account")
        XCTAssertFalse(model.accountDeletionInFlight)
        await model.load()
        XCTAssertFalse(confirmation.isPresented, "A cancelled attempt does not come back by itself")
    }

    func testRefusedProofAsksAgainWithoutAnErrorAndThenDeletes() async throws {
        let (model, logout) = try await makeReadyModel()
        CannedFeedURLProtocol.requestHandlers["DELETE \(deletionPath)"] = nil
        CannedFeedURLProtocol.queuedHandlers[deletionPath] = [
            (Data(#"{"code":"MFA_REAUTH_REQUIRED"}"#.utf8), 403, 0),
            (Data(#"{"logout":true}"#.utf8), 202, 0)
        ]
        let confirmation = try XCTUnwrap(model.freshConfirmation)
        let running = await startConfirmed(model) { await model.deleteAccount() }
        await waitForAccountConfirmationState { confirmation.isPresented && confirmation.methods != nil }
        XCTAssertNil(model.statusMessage)
        guard case .loaded = model.state else { return XCTFail("Unexpected state \(model.state)") }

        CannedFeedURLProtocol.handlers["/api/v1/auth/mfa/re-auth/totp/verification"] = (
            Data(#"{"re_auth_token":"second-proof"}"#.utf8), 200
        )
        await confirmPendingAccountChange(model)
        await running.value

        XCTAssertEqual(try sentProofs(), ["fresh-settings-proof", "second-proof"])
        XCTAssertEqual(logout.count, 1)
    }

    func testAccountChangeBeforeTheRetrySendsNothingMore() async throws {
        for identityChanges in [true, false] {
            let (model, logout) = try await makeReadyModel()
            let client = try XCTUnwrap(model.client)
            CannedFeedURLProtocol.requestHandlers["DELETE \(deletionPath)"] = (
                Data(#"{"code":"MFA_REAUTH_REQUIRED"}"#.utf8), 403
            )
            let confirmation = try XCTUnwrap(model.freshConfirmation)
            let running = await startConfirmed(model) { await model.deleteAccount() }
            await waitForAccountConfirmationState { confirmation.isPresented && confirmation.methods != nil }
            if identityChanges {
                CannedFeedURLProtocol.handlers["/api/v1/my/identity"] = (
                    PrivateUserTestFixture.identityEnvelope(id: "user-2", username: "carol"), 200
                )
            } else {
                client.fenceSessionRequests()
            }
            await confirmPendingAccountChange(model)
            await running.value

            XCTAssertEqual(deletionRequests().count, 1)
            XCTAssertEqual(logout.count, 0)
            XCTAssertNil(model.statusMessage)
        }
    }

    func testSessionSwitchAfterARefusedProofOpensNoSecondDialog() async throws {
        let (model, logout) = try await makeReadyModel()
        let client = try XCTUnwrap(model.client)
        CannedFeedURLProtocol.requestHandlers["DELETE \(deletionPath)"] = (
            Data(#"{"code":"MFA_REAUTH_REQUIRED"}"#.utf8), 403
        )
        CannedFeedURLProtocol.suspendResponse(path: deletionPath)
        defer { CannedFeedURLProtocol.releaseResponse(path: deletionPath) }
        let confirmation = try XCTUnwrap(model.freshConfirmation)
        let running = await startConfirmed(model) { await model.deleteAccount() }
        let sent = await CannedFeedURLProtocol.waitForSuspendedResponse(path: deletionPath)
        XCTAssertTrue(sent)
        // The session changes and Settings does not reload.
        let cookies = await client.cookieStorage
        try cookies.setCookie(XCTUnwrap(HTTPCookie(properties: [
            .name: "st", .value: "another-account", .domain: "localhost", .path: "/"
        ])))
        let asked = confirmation.generation

        CannedFeedURLProtocol.releaseResponse(path: deletionPath)
        await running.value

        XCTAssertEqual(confirmation.generation, asked)
        XCTAssertFalse(confirmation.isPresented)
        XCTAssertEqual(deletionRequests().count, 1)
        XCTAssertEqual(logout.count, 0)
        XCTAssertNil(model.statusMessage)
    }

    func testProofArrivingWhileTheSameAccountReloadsStillDeletes() async throws {
        let (model, logout) = try await makeReadyModel()
        let identityPath = "/api/v1/my/identity"
        let confirmation = try XCTUnwrap(model.freshConfirmation)
        let running = Task { await model.deleteAccount() }
        await waitForAccountConfirmationState { confirmation.isPresented && confirmation.methods != nil }
        CannedFeedURLProtocol.suspendResponse(path: identityPath)
        defer { CannedFeedURLProtocol.releaseResponse(path: identityPath) }
        let reload = Task { await model.load() }
        let loading = await CannedFeedURLProtocol.waitForSuspendedResponse(path: identityPath)
        XCTAssertTrue(loading)
        XCTAssertNil(model.identity)

        await confirmPendingAccountChange(model)
        let checking = await CannedFeedURLProtocol.waitForSuspendedResponse(path: identityPath, minimumCount: 2)
        XCTAssertTrue(checking, "The deletion goes on to check who is signed in")
        CannedFeedURLProtocol.releaseResponse(path: identityPath)
        await running.value
        await reload.value

        XCTAssertEqual(try sentProofs(), ["fresh-settings-proof"])
        XCTAssertEqual(logout.count, 1)
    }

    func testInterruptionAfterTheRequestLeftIsShownAsAnError() async throws {
        let (model, logout) = try await makeReadyModel()
        let client = try XCTUnwrap(model.client)
        CannedFeedURLProtocol.suspendResponse(path: deletionPath)
        defer { CannedFeedURLProtocol.releaseResponse(path: deletionPath) }
        let barrier = CannedFeedURLProtocol.requestBarrier(path: deletionPath, method: "DELETE")
        let running = await startConfirmed(model) { await model.deleteAccount() }
        _ = try await barrier.wait()
        client.fenceSessionRequests()
        CannedFeedURLProtocol.releaseResponse(path: deletionPath)
        await running.value

        XCTAssertNotNil(model.statusMessage)
        XCTAssertEqual(logout.count, 0)
    }

    func testFailureAfterTheRequestLeftIsShownEvenWhenAReloadFindsTheSessionGone() async throws {
        let (model, logout) = try await makeReadyModel()
        CannedFeedURLProtocol.requestHandlers["DELETE \(deletionPath)"] = (Data("{}".utf8), 500)
        CannedFeedURLProtocol.suspendResponse(path: deletionPath)
        defer { CannedFeedURLProtocol.releaseResponse(path: deletionPath) }
        let barrier = CannedFeedURLProtocol.requestBarrier(path: deletionPath, method: "DELETE")
        let running = await startConfirmed(model) { await model.deleteAccount() }
        _ = try await barrier.wait()
        CannedFeedURLProtocol.requestHandlers["GET /api/v1/my/identity"] = (Data("{}".utf8), 401)
        await model.load()
        CannedFeedURLProtocol.releaseResponse(path: deletionPath)
        await running.value

        XCTAssertNil(model.identity)
        XCTAssertNotNil(model.statusMessage)
        XCTAssertEqual(logout.count, 0)
    }

    func testSuccessfulDeletionSignsOutOnceWhenAReloadFindsTheSessionGone() async throws {
        let (model, logout) = try await makeReadyModel()
        try await deleteWhileReloading(model) {
            CannedFeedURLProtocol.requestHandlers["GET /api/v1/my/identity"] = (Data("{}".utf8), 401)
        }

        XCTAssertNil(model.identity)
        XCTAssertEqual(logout.count, 1)
        XCTAssertEqual(uiEnglish(model.statusMessage), "Account deleted")
    }

    func testSuccessfulDeletionDoesNotSignOutAnotherSignedInAccount() async throws {
        let (model, logout) = try await makeReadyModel()
        try await deleteWhileReloading(model) {
            CannedFeedURLProtocol.handlers["/api/v1/my/identity"] = (
                PrivateUserTestFixture.identityEnvelope(id: "user-2", username: "bob"), 200
            )
        }

        XCTAssertEqual(model.identity?.id, "user-2")
        XCTAssertEqual(logout.count, 0)
    }

    func testCredentialChangeDuringConfirmationSendsNothing() async throws {
        let (model, logout) = try await makeReadyModel()
        let client = try XCTUnwrap(model.client)
        try await runConfirmed(model) {
            let cookies = await client.cookieStorage
            try cookies.setCookie(XCTUnwrap(HTTPCookie(properties: [
                .name: "st", .value: "another-account", .domain: "localhost", .path: "/"
            ])))
        }
        assertNothingWasDeleted(model, logout)
    }

    func testSessionReplacementDuringConfirmationSendsNothing() async throws {
        let (model, logout) = try await makeReadyModel()
        let client = try XCTUnwrap(model.client)
        try await runConfirmed(model) { client.fenceSessionRequests() }
        assertNothingWasDeleted(model, logout)
    }

    /// The page still shows the old account, but another one is signed in.
    func testAnotherSignedInAccountIsNeverAskedToDeleteTheOneShown() async throws {
        let (model, logout) = try await makeReadyModel()
        CannedFeedURLProtocol.handlers["/api/v1/my/identity"] = (
            PrivateUserTestFixture.identityEnvelope(id: "user-2", username: "carol"), 200
        )
        try await runConfirmed(model) {}
        assertNothingWasDeleted(model, logout)
    }

    func testReloadIntoAnotherAccountDropsThePhraseAndSendsNothing() async throws {
        let (model, logout) = try await makeReadyModel()
        try await runConfirmed(model) {
            CannedFeedURLProtocol.handlers["/api/v1/my/identity"] = (
                PrivateUserTestFixture.identityEnvelope(id: "user-2", username: "bob"), 200
            )
            await model.load()
        }
        XCTAssertEqual(model.identity?.id, "user-2")
        XCTAssertEqual(model.deleteConfirmation, "")
        XCTAssertEqual(deletionRequests().count, 0)
        XCTAssertEqual(logout.count, 0)
    }

    func testOwnerInvalidationDuringConfirmationSendsNothing() async throws {
        let (model, logout) = try await makeReadyModel()
        try await runConfirmed(model) { model.invalidateApiKeyRotationOwner() }
        XCTAssertEqual(deletionRequests().count, 0)
        XCTAssertEqual(logout.count, 0)
    }

    func testServerFailureIsShownAndKeepsThePhrase() async throws {
        let (model, logout) = try await makeReadyModel()
        CannedFeedURLProtocol.requestHandlers["DELETE \(deletionPath)"] = (Data("{}".utf8), 500)
        try await runConfirmed(model) {}
        XCTAssertNotNil(model.statusMessage)
        XCTAssertEqual(model.deleteConfirmation, "delete my account")
        XCTAssertEqual(logout.count, 0)
    }

    /// Holds the `DELETE`, reloads the page after `change`, then lets the deletion succeed.
    private func deleteWhileReloading(_ model: SettingsViewModel, after change: () -> Void) async throws {
        CannedFeedURLProtocol.suspendResponse(path: deletionPath)
        defer { CannedFeedURLProtocol.releaseResponse(path: deletionPath) }
        let barrier = CannedFeedURLProtocol.requestBarrier(path: deletionPath, method: "DELETE")
        let running = await startConfirmed(model) { await model.deleteAccount() }
        _ = try await barrier.wait()
        change()
        await model.load()
        CannedFeedURLProtocol.releaseResponse(path: deletionPath)
        await running.value
    }

    private func runConfirmed(_ model: SettingsViewModel, during change: () async throws -> Void) async throws {
        let confirmation = try XCTUnwrap(model.freshConfirmation)
        let running = Task { await model.deleteAccount() }
        await waitForAccountConfirmationState { confirmation.isPresented && confirmation.methods != nil }
        try await change()
        await confirmPendingAccountChange(model)
        await running.value
    }

    private func assertNothingWasDeleted(_ model: SettingsViewModel, _ logout: Logout) {
        XCTAssertEqual(deletionRequests().count, 0)
        XCTAssertEqual(logout.count, 0)
        XCTAssertNil(model.statusMessage)
        guard case .loaded = model.state else { return XCTFail("Unexpected state \(model.state)") }
    }

    private func makeReadyModel() async throws -> (SettingsViewModel, Logout) {
        CannedFeedURLProtocol.reset()
        seedSettingsResponses()
        // Building a test client also registers the confirmation responses that reset() removed.
        let seeded = try makeFreshAccountSettingsTestClient()
        let logout = Logout()
        let model = SettingsViewModel(client: seeded, onLogoutRequired: { logout.count += 1 })
        await model.load()
        model.deleteConfirmation = "delete my account"
        CannedFeedURLProtocol.requestHandlers["DELETE \(deletionPath)"] = (Data(#"{"logout":true}"#.utf8), 202)
        return (model, logout)
    }

    private func deletionRequests() -> [CannedFeedURLProtocol.CapturedRequest] {
        CannedFeedURLProtocol.capturedRequests.filter { $0.method == "DELETE" && $0.url.path == deletionPath }
    }

    private func sentProofs() throws -> [String] {
        try deletionRequests().map { request in
            let body = try XCTUnwrap(request.body)
            let json = try XCTUnwrap(JSONSerialization.jsonObject(with: Data(body.utf8)) as? [String: Any])
            return try XCTUnwrap(json["re_auth_token"] as? String)
        }
    }
}
