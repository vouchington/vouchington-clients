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
final class SignInFactorSurfaceTests: NativeRouteSurfaceViewModelTestCase {
    private let devices = "/api/v1/auth/passkeys"
    private let apps = "/api/v1/auth/totp"

    private func factors() throws -> SignInFactorSettings {
        let client = try makeFreshAccountSettingsTestClient()
        return SignInFactorSettings(
            client: client,
            confirmation: FreshAccountConfirmationViewModel(client: client),
            accountID: "surface-test"
        )
    }

    private func text(_ key: UiMessageKey) -> String {
        UiMessages.string(key, locale: .english)
    }

    func testStaffCanReachManualEnrollmentAndDismissItBeforeSaving() async throws {
        let model = try factors()
        let view = SignInFactorSection(model: model).environment(\.locale, Locale(identifier: "en"))
        CannedFeedURLProtocol.requestHandlers["POST \(apps)"] = (ApiFixtureLoader.data("native.auth.totp.setup"), 200)
        try view.inspect().find(button: text(.extractedMyTotpManagerAddAuthenticator5e75b362)).tap()
        try view.inspect().find(ViewType.TextField.self).setInput("My app")
        try view.inspect().find(button: text(.extractedTotpManagerSetupFlowStartSetup76e684d8)).tap()
        await confirm(model)
        XCTAssertNotNil(model.setup)
        XCTAssertNoThrow(try view.inspect()
            .find(text: text(.extractedTotpManagerSetupFlowOrEnterThisCodeManuallyBab8ed0c)))
        XCTAssertThrowsError(try view.inspect().find(ViewType.SecureField.self))
        try view.inspect().find(button: text(.extractedTotpManagerAuthenticatorListConfirmEebdd24a)).tap()
        await confirm(model)
        XCTAssertNoThrow(try view.inspect().find(ViewType.SecureField.self))
        let verify = text(.extractedTotpManagerSetupFlowVerifyAndSave42090fcb)
        XCTAssertTrue(try view.inspect().find(button: verify).isDisabled())
        model.code = "123456"
        XCTAssertFalse(try view.inspect().find(button: verify).isDisabled())
        try view.inspect().find(button: text(.commonCancel)).tap()
        XCTAssertNil(model.setup)
        XCTAssertNil(model.verificationProof)
        XCTAssertTrue(model.code.isEmpty)
        XCTAssertThrowsError(try view.inspect().find(ViewType.SecureField.self))
    }

    func testIndependentListsRetryAndForwardTheirOwnOpaqueCursor() async throws {
        let model = try factors()
        let app = ApiFixtureLoader.data("native.auth.totp.list")
        CannedFeedURLProtocol.handlers[devices] = (Data("{}".utf8), 500)
        CannedFeedURLProtocol.queuedHandlers[apps] = [
            (Data(#"{"results":[],"page_info":{"has_next_page":true,"end_cursor":"a&b"}}"#.utf8), 200, 0),
            (app, 200, 0)
        ]
        await model.load()
        XCTAssertNotNil(model[.passkey].lastError)
        XCTAssertTrue(model[.authenticator].hasMore)
        await model.loadMore(.authenticator)
        XCTAssertTrue(try XCTUnwrap(CannedFeedURLProtocol.capturedURLs.last?.query).contains("after=a%26b"))
        CannedFeedURLProtocol.handlers[devices] = (ApiFixtureLoader.data("native.auth.passkeys.list"), 200)
        await model.loadMore(.passkey)
        let view = SignInFactorSection(model: model).environment(\.locale, Locale(identifier: "en"))
        XCTAssertNoThrow(try view.inspect().find(text: "Device"))
        XCTAssertNoThrow(try view.inspect().find(text: "Fixture"))
        let buttons = try view.inspect().findAll(ViewType.Button.self)
        try XCTUnwrap(buttons.first).tap()
        await waitForAccountConfirmationState { model.confirmation.isPresented }
        model.confirmation.cancel()
        await waitForAccountConfirmationState { !model.busy }
        XCTAssertFalse(CannedFeedURLProtocol.capturedMethods.contains("DELETE"))
        XCTAssertEqual(model[.passkey].items.count, 1)
        XCTAssertEqual(model[.authenticator].items.count, 1)
    }

    private func confirm(_ model: SignInFactorSettings) async {
        let confirmation = model.confirmation
        await waitForAccountConfirmationState { confirmation.isPresented && confirmation.methods != nil }
        confirmation.usingEmail = false
        confirmation.code = "123456"
        await confirmation.verifyCode()
        await waitForAccountConfirmationState { !model.busy }
    }
}
