import Foundation
@testable import VouchaAPI
@testable import VouchaFeatures
import XCTest

@MainActor
final class SettingsViewModelApiKeyConfirmationTests: NativeRouteSurfaceViewModelTestCase,
    CompleteSettingsResponseSeeding {
    private enum Action: CaseIterable {
        case create, rotate

        var path: String {
            self == .create ? "/api/v1/my/api-keys" : "/api/v1/my/api-keys/key-1/rotate"
        }

        var fixture: String {
            self == .create ? "native.my.api-keys.create" : "native.my.api-keys.rotate"
        }

        @MainActor
        func perform(_ model: SettingsViewModel) async {
            if self == .create {
                await model.createApiKey()
            } else {
                await model.rotateApiKey(id: "key-1")
            }
        }
    }

    func testEachActionAsksForApiKeyConfirmationAndSendsTheProof() async throws {
        for action in Action.allCases {
            let model = try await makeReadyModel()
            stubIssue(action)
            let confirmation = try XCTUnwrap(model.freshConfirmation)
            let running = Task { await action.perform(model) }
            await waitForAccountConfirmationState { confirmation.isPresented && confirmation.methods != nil }
            XCTAssertEqual(confirmation.descriptionKey, .settingsApiKeysReauthDescription)
            XCTAssertEqual(issueRequests(action).count, 0, "Nothing is sent before the member confirms")

            await confirmPendingAccountChange(model)
            await running.value

            XCTAssertEqual(try sentProofs(action), ["fresh-settings-proof"])
            XCTAssertNotNil(model.latestRawAPIKey)
        }
    }

    func testCancellingSendsNothingShowsNoErrorAndKeepsTheChoices() async throws {
        for action in Action.allCases {
            let model = try await makeReadyModel()
            stubIssue(action)
            let confirmation = try XCTUnwrap(model.freshConfirmation)
            let running = Task { await action.perform(model) }
            await waitForAccountConfirmationState { confirmation.isPresented }
            confirmation.cancel()
            await running.value

            XCTAssertEqual(issueRequests(action).count, 0)
            XCTAssertNil(model.latestRawAPIKey)
            XCTAssertNil(model.statusMessage)
            guard case .loaded = model.state else { return XCTFail("Unexpected state \(model.state)") }
            XCTAssertEqual(model.apiKeyLabel, "Agent")
            XCTAssertEqual(model.apiKeyLifetimeDays, 30)
            XCTAssertEqual(model.apiKeyScopeSelection.permissions, ["feed:read"])
            XCTAssertFalse(model.apiKeySecretOperationInFlight)
            XCTAssertFalse(model.apiKeyCreationInFlight)
            XCTAssertTrue(model.apiKeyRotationInFlight.isEmpty)
        }
    }

    func testRefusedProofAsksAgainWithoutAnErrorAndThenSucceeds() async throws {
        for action in Action.allCases {
            let model = try await makeReadyModel()
            CannedFeedURLProtocol.queuedHandlers[action.path] = [
                (Data(#"{"code":"MFA_REAUTH_REQUIRED"}"#.utf8), 403, 0),
                (ApiFixtureLoader.data(action.fixture), 201, 0)
            ]
            let confirmation = try XCTUnwrap(model.freshConfirmation)
            let running = await startConfirmed(model) { await action.perform(model) }
            await waitForAccountConfirmationState { confirmation.isPresented && confirmation.methods != nil }
            XCTAssertNil(model.statusMessage)
            guard case .loaded = model.state else { return XCTFail("Unexpected state \(model.state)") }

            CannedFeedURLProtocol.handlers["/api/v1/auth/mfa/re-auth/totp/verification"] = (
                Data(#"{"re_auth_token":"second-proof"}"#.utf8), 200
            )
            await confirmPendingAccountChange(model)
            await running.value

            XCTAssertEqual(try sentProofs(action), ["fresh-settings-proof", "second-proof"])
            XCTAssertNotNil(model.latestRawAPIKey)
        }
    }

    func testAccountChangeDuringConfirmationDoesNotSendTheRequest() async throws {
        for action in Action.allCases {
            let model = try await makeReadyModel()
            let client = try XCTUnwrap(model.client)
            stubIssue(action)
            let confirmation = try XCTUnwrap(model.freshConfirmation)
            let running = Task { await action.perform(model) }
            await waitForAccountConfirmationState { confirmation.isPresented && confirmation.methods != nil }
            let cookies = await client.cookieStorage
            try cookies.setCookie(XCTUnwrap(HTTPCookie(properties: [
                .name: "st", .value: "another-account", .domain: "localhost", .path: "/"
            ])))
            confirmation.usingEmail = false
            confirmation.code = "123456"
            await confirmation.verifyCode()
            await running.value

            XCTAssertEqual(issueRequests(action).count, 0)
            XCTAssertNil(model.latestRawAPIKey)
            XCTAssertNil(model.statusMessage)
        }
    }

    func testOwnerInvalidationDuringConfirmationDoesNotSendTheRequest() async throws {
        for action in Action.allCases {
            let model = try await makeReadyModel()
            stubIssue(action)
            let running = Task { await action.perform(model) }
            let confirmation = try XCTUnwrap(model.freshConfirmation)
            await waitForAccountConfirmationState { confirmation.isPresented && confirmation.methods != nil }
            model.invalidateApiKeyRotationOwner()
            await confirmPendingAccountChange(model)
            await running.value

            XCTAssertEqual(issueRequests(action).count, 0)
            XCTAssertNil(model.latestRawAPIKey)
        }
    }

    func testReloadDuringConfirmationStillShowsTheKeyAndRefreshesTheList() async throws {
        for action in Action.allCases {
            let model = try await makeReadyModel()
            let confirmation = try XCTUnwrap(model.freshConfirmation)
            let running = Task { await action.perform(model) }
            await waitForAccountConfirmationState { confirmation.isPresented && confirmation.methods != nil }
            await model.load()
            XCTAssertTrue(confirmation.isPresented)
            stubIssue(action)
            let listReads = CannedFeedURLProtocol.capturedRequests.count(where: isListRead)

            await confirmPendingAccountChange(model)
            await running.value

            XCTAssertNotNil(model.latestRawAPIKey)
            if action == .rotate {
                XCTAssertEqual(CannedFeedURLProtocol.capturedRequests.count(where: isListRead), listReads + 1)
            }
        }
    }

    func testReloadStartedBeforeARotationCannotRestoreTheOldList() async throws {
        let listPath = "/api/v1/my/api-keys"
        let model = try await makeReadyModel()
        let oldIds = model.apiKeys.map(\.id)
        stubIssue(.rotate)
        let confirmation = try XCTUnwrap(model.freshConfirmation)
        let rotation = Task { await Action.rotate.perform(model) }
        await waitForAccountConfirmationState { confirmation.isPresented && confirmation.methods != nil }
        CannedFeedURLProtocol.suspendResponse(path: listPath)
        defer { CannedFeedURLProtocol.releaseResponse(path: listPath) }
        let reload = Task { await model.load() }
        let reloadRead = await CannedFeedURLProtocol.waitForSuspendedResponse(path: listPath)
        XCTAssertTrue(reloadRead)
        // The refresh after the rotation fails, so the screen keeps the key it was just given.
        CannedFeedURLProtocol.handlers[listPath] = (Data("{}".utf8), 400)

        await confirmPendingAccountChange(model)
        let refreshRead = await CannedFeedURLProtocol.waitForSuspendedResponse(path: listPath, minimumCount: 2)
        XCTAssertTrue(refreshRead)
        CannedFeedURLProtocol.releaseNewestResponse(path: listPath)
        await rotation.value
        let rotatedIds = model.apiKeys.map(\.id)
        CannedFeedURLProtocol.releaseResponse(path: listPath)
        await reload.value

        XCTAssertNotEqual(rotatedIds, oldIds)
        XCTAssertEqual(model.apiKeys.map(\.id), rotatedIds)
    }

    func testRefusedProofLeavesANewerReloadLoading() async throws {
        let createPath = "/api/v1/my/api-keys"
        let identityPath = "/api/v1/my/identity"
        let model = try await makeReadyModel()
        CannedFeedURLProtocol.requestHandlers["POST \(createPath)"] = (
            Data(#"{"code":"MFA_REAUTH_REQUIRED"}"#.utf8), 403
        )
        CannedFeedURLProtocol.suspendResponse(path: createPath)
        CannedFeedURLProtocol.suspendResponse(path: identityPath)
        defer {
            CannedFeedURLProtocol.releaseResponse(path: createPath)
            CannedFeedURLProtocol.releaseResponse(path: identityPath)
        }
        let confirmation = try XCTUnwrap(model.freshConfirmation)
        let creation = await startConfirmed(model) { await model.createApiKey() }
        let sent = await CannedFeedURLProtocol.waitForSuspendedResponse(path: createPath)
        XCTAssertTrue(sent)
        let reload = Task { await model.load() }
        let reloading = await CannedFeedURLProtocol.waitForSuspendedResponse(path: identityPath)
        XCTAssertTrue(reloading)

        CannedFeedURLProtocol.releaseResponse(path: createPath)
        await waitForAccountConfirmationState { confirmation.isPresented }
        XCTAssertTrue(model.isLoading)
        confirmation.cancel()
        await creation.value
        XCTAssertTrue(model.isLoading)

        CannedFeedURLProtocol.releaseResponse(path: identityPath)
        await reload.value
    }

    private func isListRead(_ request: CannedFeedURLProtocol.CapturedRequest) -> Bool {
        request.method == "GET" && request.url.path == "/api/v1/my/api-keys"
    }

    private func makeReadyModel() async throws -> SettingsViewModel {
        CannedFeedURLProtocol.reset()
        seedSettingsResponses()
        // Building a test client also registers the confirmation responses that reset() removed.
        let seeded = try makeFreshAccountSettingsTestClient()
        let model = SettingsViewModel(client: seeded, now: { SettingsCredentialsTestData.apiKeyNow })
        await model.load()
        model.apiKeyLabel = "Agent"
        model.setApiKeyScope("feed:read", selected: true)
        model.setApiKeyLifetimeDays(30)
        XCTAssertTrue(model.canCreateApiKey)
        return model
    }

    /// The list and create routes share a path, so the issue response is stubbed by method.
    private func stubIssue(_ action: Action) {
        CannedFeedURLProtocol.requestHandlers["POST \(action.path)"] = (ApiFixtureLoader.data(action.fixture), 201)
    }

    private func issueRequests(_ action: Action) -> [CannedFeedURLProtocol.CapturedRequest] {
        CannedFeedURLProtocol.capturedRequests.filter { $0.method == "POST" && $0.url.path == action.path }
    }

    private func sentProofs(_ action: Action) throws -> [String] {
        try issueRequests(action).map { request in
            let body = try XCTUnwrap(request.body)
            let json = try XCTUnwrap(JSONSerialization.jsonObject(with: Data(body.utf8)) as? [String: Any])
            return try XCTUnwrap(json["re_auth_token"] as? String)
        }
    }
}

extension SettingsViewModelApiKeyConfirmationTests {
    func testSessionChangeAfterARefusedProofAsksAndSendsNothingMore() async throws {
        for action in Action.allCases {
            let model = try await makeReadyModel()
            let client = try XCTUnwrap(model.client)
            CannedFeedURLProtocol.requestHandlers["POST \(action.path)"] = (
                Data(#"{"code":"MFA_REAUTH_REQUIRED"}"#.utf8), 403
            )
            CannedFeedURLProtocol.suspendResponse(path: action.path)
            defer { CannedFeedURLProtocol.releaseResponse(path: action.path) }
            let confirmation = try XCTUnwrap(model.freshConfirmation)
            let running = await startConfirmed(model) { await action.perform(model) }
            let sent = await CannedFeedURLProtocol.waitForSuspendedResponse(path: action.path)
            XCTAssertTrue(sent)
            // The session changes and Settings does not reload.
            let cookies = await client.cookieStorage
            try cookies.setCookie(XCTUnwrap(HTTPCookie(properties: [
                .name: "st", .value: "another-account", .domain: "localhost", .path: "/"
            ])))
            let asked = confirmation.generation

            CannedFeedURLProtocol.releaseResponse(path: action.path)
            await running.value

            XCTAssertEqual(confirmation.generation, asked)
            XCTAssertFalse(confirmation.isPresented)
            XCTAssertEqual(issueRequests(action).count, 1)
            XCTAssertNil(model.statusMessage)
            XCTAssertNil(model.latestRawAPIKey)
        }
    }
}
