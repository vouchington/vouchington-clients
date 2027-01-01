import Foundation
import Observation
import VouchaAPI
import VouchaCore
@testable import VouchaFeatures
import XCTest

/// The code under test compares an authorization's expiry with the real clock, so a fixed date would
/// fail once that day comes.
func futureExpiry() -> String {
    Date().addingTimeInterval(60 * 60).ISO8601Format()
}

@MainActor
func makeFreshAccountSettingsTestClient(
    cookieStorage: HTTPCookieStorage? = URLSessionConfiguration.ephemeral.httpCookieStorage
) throws -> APIClient {
    let cookies = try XCTUnwrap(cookieStorage)
    for name in ["dt", "st"] {
        try cookies.setCookie(XCTUnwrap(HTTPCookie(properties: [
            .name: name, .value: "settings-\(name)", .domain: "localhost", .path: "/"
        ])))
    }
    CannedFeedURLProtocol.handlers["/api/v1/auth/re-auth/methods"] = (
        Data(#"{"has_email":false,"has_passkey":false,"has_totp":true,"providers":[]}"#.utf8), 200
    )
    CannedFeedURLProtocol.handlers["/api/v1/auth/mfa/re-auth/totp/verification"] = (
        Data(#"{"re_auth_token":"fresh-settings-proof"}"#.utf8), 200
    )
    return APIClient(
        config: AppConfig(baseURL: URL(string: "http://localhost:2999")!, turnstileSiteKey: "test-site-key"),
        cookieStorage: cookies,
        protocolClasses: [CannedFeedURLProtocol.self],
        bootstrapSession: false
    )
}

extension XCTestCase {
    @MainActor
    func waitForAccountConfirmationState(_ condition: @escaping @MainActor () -> Bool) async {
        let ready = expectation(description: "Fresh confirmation reaches expected state")
        var active = true
        defer { active = false }
        func observe() {
            guard active else { return }
            if condition() {
                active = false
                ready.fulfill()
                return
            }
            withObservationTracking { _ = condition() } onChange: {
                Task { @MainActor in observe() }
            }
        }
        observe()
        await fulfillment(of: [ready], timeout: 2)
    }

    @MainActor
    func confirmAccountChange(
        _ confirmation: FreshAccountConfirmationViewModel,
        operation: @escaping @MainActor () async -> Void
    ) async {
        let owner = confirmation.generation
        let operationTask = Task { await operation() }
        await waitForAccountConfirmationState {
            confirmation.generation != owner && confirmation.isPresented && confirmation.methods != nil
        }
        guard confirmation.generation != owner, confirmation.isPresented, confirmation.methods != nil else {
            confirmation.cancel()
            operationTask.cancel()
            await operationTask.value
            return
        }
        confirmation.usingEmail = false
        confirmation.code = "123456"
        await confirmation.verifyCode()
        await operationTask.value
    }
}

extension XCTestCase {
    /// Starts an API-key action, confirms it with an authenticator code, and returns the running action.
    @MainActor
    func startConfirmed(
        _ model: SettingsViewModel,
        operation: @escaping @MainActor () async -> Void
    ) async -> Task<Void, Never> {
        let task = Task { await operation() }
        await confirmPendingAccountChange(model)
        return task
    }

    @MainActor
    func confirmPendingAccountChange(_ model: SettingsViewModel) async {
        guard let confirmation = model.freshConfirmation else { return XCTFail("No confirmation flow") }
        await waitForAccountConfirmationState { confirmation.isPresented && confirmation.methods != nil }
        confirmation.usingEmail = false
        confirmation.code = "123456"
        await confirmation.verifyCode()
    }
}
