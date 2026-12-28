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
final class SettingsPasskeyRegistrationTests: NativeRouteSurfaceViewModelTestCase {
    private let options = "/api/v1/auth/passkeys/registration/options"
    private let verify = "/api/v1/auth/passkeys/registration/verify"

    private func settings() throws -> SignInFactorSettings {
        let client = try makeFreshAccountSettingsTestClient()
        CannedFeedURLProtocol.handlers[options] = (
            ApiFixtureLoader.data("native.auth.passkeys.registration.options"),
            200
        )
        CannedFeedURLProtocol.handlers[verify] = (
            ApiFixtureLoader.data("native.auth.passkeys.registration.verify"),
            200
        )
        CannedFeedURLProtocol.handlers["/api/v1/auth/passkeys"] = (
            ApiFixtureLoader.data("native.auth.passkeys.list"),
            200
        )
        return SignInFactorSettings(client: client, confirmation: .init(client: client))
    }

    private func register(_ model: SignInFactorSettings) async {
        model.addingPasskey = true
        await confirmAccountChange(model.confirmation) {
            await model.addPasskey(defaultName: "Default name")
        }
    }

    func testProviderRequiresExplicitOptInAndExactProductionOrigin() throws {
        let production = try XCTUnwrap(URL(string: "https://voucha.ai"))
        XCTAssertNil(SignInFactorSettings.platformCreator(baseURL: production, enabled: false))
        XCTAssertNotNil(SignInFactorSettings.platformCreator(baseURL: production, enabled: true))
        for host in ["http://voucha.ai", "https://voucha.ai.example", "https://voucha.ai:1234", "https://example.org"] {
            let url = try XCTUnwrap(URL(string: host))
            XCTAssertNil(SignInFactorSettings.platformCreator(baseURL: url, enabled: true))
        }
    }

    func testUnsupportedSettingsDoNotOfferOrStartRegistration() async throws {
        let model = try settings()
        let view = SignInFactorSection(model: model).environment(\.locale, Locale(identifier: "en"))
        let title = UiMessages.string(.extractedMyPasskeyManagerAddPasskeyFfc92f64, locale: .english)
        XCTAssertThrowsError(try view.inspect().find(button: title))
        model.addingPasskey = true
        await model.addPasskey(defaultName: "Device")
        XCTAssertFalse(model.confirmation.isPresented)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(options), 0)
    }

    func testOverlongNameStopsBeforeConfirmation() async throws {
        let model = try settings()
        model.createPasskey = { _ in throw AccountConfirmationError.unavailableMethod }
        model.addingPasskey = true
        model.name = String(repeating: "a", count: 101)
        let view = SignInFactorSection(model: model).environment(\.locale, Locale(identifier: "en"))
        let create = UiMessages.string(.extractedPasskeyManagerAddPasskeyFormCreatePasskeyFb92febd, locale: .english)
        try view.inspect().find(button: create).tap()
        await waitForAccountConfirmationState { model.message != nil }
        XCTAssertEqual(model.message, .extractedMyPasskeyManagerFailedToAddPasskeyAe611a4c)
        XCTAssertFalse(model.confirmation.isPresented)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(options), 0)
    }

    func testSupportedSettingsOpenFormAndPreserveExistingPasskeysOnSuccess() async throws {
        let model = try settings()
        model.createPasskey = { _ in ["rawId": .string("test")] }
        // The canonical list and registration example share one ID. Seed a different existing row.
        let list = String(decoding: ApiFixtureLoader.data("native.auth.passkeys.list"), as: UTF8.self)
        let existing = list.replacingOccurrences(of: "000000001046", with: "000000001047")
        CannedFeedURLProtocol.handlers["/api/v1/auth/passkeys"] = (Data(existing.utf8), 200)
        await model.loadMore(.passkey)
        let prior = model[.passkey].items.map(\.id)
        XCTAssertEqual(prior.count, 1)
        let view = SignInFactorSection(model: model).environment(\.locale, Locale(identifier: "en"))
        let title = UiMessages.string(.extractedMyPasskeyManagerAddPasskeyFfc92f64, locale: .english)
        try view.inspect().find(button: title).tap()
        XCTAssertTrue(model.addingPasskey)
        let create = UiMessages.string(.extractedPasskeyManagerAddPasskeyFormCreatePasskeyFb92febd, locale: .english)
        XCTAssertNoThrow(try view.inspect().find(button: create))
        model.name = "  Device  "
        await register(model)
        XCTAssertEqual(model.message, .extractedMyPasskeyManagerPasskeyAddedSuccessfully6cfc7389)
        XCTAssertEqual(model[.passkey].items.map(\.id), ["70000000-0000-7000-8000-000000001046"] + prior)
        XCTAssertFalse(model.addingPasskey)
        XCTAssertTrue(model.name.isEmpty)
        XCTAssertNil(model.registrationTask)
        XCTAssertEqual(try submittedName(), "Device")
    }

    func testCancellationAndFailureDoNotChangeTheListOrSendVerification() async throws {
        let model = try settings()
        model.createPasskey = { _ in throw CancellationError() }
        await register(model)
        XCTAssertEqual(model.message, .extractedMyPasskeyManagerPasskeyRegistrationWasCancelled230bcff5)
        model.createPasskey = { _ in throw AccountConfirmationError.unavailableMethod }
        await register(model)
        XCTAssertEqual(model.message, .extractedMyPasskeyManagerFailedToAddPasskeyAe611a4c)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(verify), 0)
        XCTAssertTrue(model[.passkey].items.isEmpty)
        XCTAssertFalse(model.busy)
    }

    func testLimitUsesLocalizedMessageAndEmptyNameUsesFallback() async throws {
        let model = try settings()
        model.createPasskey = { _ in ["rawId": .string("test")] }
        CannedFeedURLProtocol.handlers[verify] = (
            Data(#"{"code":"PASSKEY_LIMIT_REACHED","message":"limit"}"#.utf8),
            400
        )
        await register(model)
        XCTAssertEqual(model.message, .settingsPasskeyLimit)
        XCTAssertEqual(try submittedName(), "Default name")
        XCTAssertTrue(model[.passkey].items.isEmpty)
    }

    func testDismissDuringCeremonyDiscardsLateCredential() async throws {
        let model = try settings()
        model.createPasskey = { [weak model] _ in
            model?.dismiss()
            return ["rawId": .string("test")]
        }
        await register(model)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(verify), 0)
        XCTAssertNil(model.message)
        XCTAssertNil(model.registrationTask)
        XCTAssertFalse(model.busy)
    }

    private func submittedName() throws -> String? {
        let body = try XCTUnwrap(CannedFeedURLProtocol.capturedRequests.first { $0.url.path == verify }?.body)
        let fields = try XCTUnwrap(JSONSerialization.jsonObject(with: Data(body.utf8)) as? [String: Any])
        return fields["name"] as? String
    }
}
