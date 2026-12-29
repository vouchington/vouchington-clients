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
    private let methods = "/api/v1/auth/passkeys"
    private let options = "/api/v1/auth/passkeys/registration/options"
    private let verify = "/api/v1/auth/passkeys/registration/verify"

    private let directory = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)

    private func settings(_ accountID: String = "owner") throws -> SignInFactorSettings {
        addTeardownBlock { [directory] in try? FileManager.default.removeItem(at: directory) }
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
        return SignInFactorSettings(
            client: client, confirmation: .init(client: client), accountID: accountID, recoveryDirectory: directory
        )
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
        XCTAssertFalse(try settings().needsPasskeyCheck)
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
        XCTAssertEqual(model.passkeyNotice, .settingsPasskeyRegistrationRefused)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(methods), 1)
        XCTAssertFalse(model.needsPasskeyCheck)
        XCTAssertFalse(try settings().needsPasskeyCheck)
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

        let other = try settings("someone-else")
        XCTAssertFalse(other.needsPasskeyCheck)
        let resumed = try settings()
        XCTAssertTrue(resumed.needsPasskeyCheck)
        let files = try FileManager.default.contentsOfDirectory(at: directory, includingPropertiesForKeys: nil)
        let marker = try Data(contentsOf: XCTUnwrap(files.first))
        let record = try XCTUnwrap(PropertyListSerialization.propertyList(
            from: marker, format: nil
        ) as? [String: Any])
        XCTAssertEqual(Set(record.keys), ["id", "refused"])
        XCTAssertNotNil((record["id"] as? String).flatMap(UUID.init(uuidString:)))
        await resumed.loadMore(.passkey)
        XCTAssertEqual(resumed.passkeyNotice, .settingsPasskeyRegistrationUnknown)
        XCTAssertFalse(resumed.needsPasskeyCheck)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(verify), 0)
    }

    func testLostVerificationResponseReloadsRegisteredMethodsWithoutReplayingProof() async throws {
        let model = try settings()
        model.createPasskey = { _ in ["rawId": .string("synthetic-credential")] }
        CannedFeedURLProtocol.handlers[verify] = (Data("{}".utf8), 200)
        await register(model)
        XCTAssertEqual(model[.passkey].items.map(\.id), ["70000000-0000-7000-8000-000000001046"])
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(verify), 1)
        XCTAssertFalse(model.addingPasskey)
        XCTAssertEqual(model.passkeyNotice, .settingsPasskeyRegistrationUnknown)
        XCTAssertFalse(CannedFeedURLProtocol.capturedMethods.contains("DELETE"))
    }

    func testAccountChangeAfterServerAcceptanceLeavesOnlyTheOriginalOwnerToReconcile() async throws {
        let model = try settings()
        model.createPasskey = { _ in ["rawId": .string("synthetic-credential")] }
        CannedFeedURLProtocol.suspendResponse(path: verify)
        let task = Task { await self.register(model) }
        let held = await CannedFeedURLProtocol.waitForSuspendedResponse(path: verify)
        XCTAssertTrue(held)
        let concurrent = try settings()
        concurrent.createPasskey = model.createPasskey
        await concurrent.loadMore(.passkey)
        XCTAssertTrue(concurrent.needsPasskeyCheck)
        XCTAssertEqual(concurrent.passkeyNotice, .settingsPasskeyRegistrationCheckFailed)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(methods), 0)
        model.client.fenceSessionRequests()
        CannedFeedURLProtocol.releaseResponse(path: verify)
        await task.value
        XCTAssertTrue(model[.passkey].items.isEmpty)
        XCTAssertNil(model.passkeyNotice)
        XCTAssertFalse(try settings("other-account").needsPasskeyCheck)

        let returned = try settings()
        returned.createPasskey = model.createPasskey
        let first = Data(#"{"results":[],"page_info":{"has_next_page":true,"end_cursor":"a&b"}}"#.utf8)
        CannedFeedURLProtocol.queuedHandlers[methods] = [
            (first, 200, 0), (Data("{}".utf8), 503, 0),
            (first, 200, 0), (ApiFixtureLoader.data("native.auth.passkeys.list"), 200, 0)
        ]
        await returned.loadMore(.passkey)
        XCTAssertTrue(returned.needsPasskeyCheck)
        XCTAssertEqual(returned.passkeyNotice, .settingsPasskeyRegistrationCheckFailed)
        XCTAssertTrue(try settings().needsPasskeyCheck)
        let view = SignInFactorSection(model: returned).environment(\.locale, Locale(identifier: "en"))
        let add = UiMessages.string(.extractedMyPasskeyManagerAddPasskeyFfc92f64, locale: .english)
        XCTAssertThrowsError(try view.inspect().find(button: add))
        let retry = UiMessages.string(.nativeCommonRetry, locale: .english)
        try view.inspect().find(button: retry).tap()
        await waitForAccountConfirmationState { !returned.needsPasskeyCheck }
        XCTAssertEqual(returned[.passkey].items.map(\.name), ["Device"])
        XCTAssertEqual(returned.passkeyNotice, .settingsPasskeyRegistrationUnknown)
        XCTAssertNoThrow(try view.inspect().find(button: add))
        XCTAssertTrue(try XCTUnwrap(CannedFeedURLProtocol.capturedURLs.last?.query).contains("after=a%26b"))
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(methods), 4)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(verify), 1)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(options), 1)
    }

    func testBadCursorAndBlankMethodKeepRetryBlocked() async throws {
        let model = try settings()
        model.createPasskey = { _ in ["rawId": .string("test")] }
        CannedFeedURLProtocol.handlers[verify] = (Data("{}".utf8), 408)
        let repeated = Data(#"{"results":[],"page_info":{"has_next_page":true,"end_cursor":"repeat"}}"#.utf8)
        CannedFeedURLProtocol.handlers[methods] = (repeated, 200)
        await register(model)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(methods), 2)
        XCTAssertTrue(model.needsPasskeyCheck)
        let invalid = String(decoding: ApiFixtureLoader.data("native.auth.passkeys.list"), as: UTF8.self)
            .replacingOccurrences(of: "70000000-0000-7000-8000-000000001046", with: " ")
        CannedFeedURLProtocol.handlers[methods] = (Data(invalid.utf8), 200)
        model.addingPasskey = true
        await model.addPasskey(defaultName: "No retry")
        XCTAssertEqual(model.passkeyNotice, .settingsPasskeyRegistrationCheckFailed)
        XCTAssertTrue(model.needsPasskeyCheck)
        XCTAssertTrue(model[.passkey].items.isEmpty)
        XCTAssertFalse(model.confirmation.isPresented)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(options), 1)
        CannedFeedURLProtocol.handlers[methods] = (ApiFixtureLoader.data("native.auth.passkeys.list"), 200)
        await model.loadMore(.passkey)
        XCTAssertEqual(model.passkeyNotice, .settingsPasskeyRegistrationUnknown)
    }

    func testRefusalSurvivesFailedRefreshAndStaleCleanupCannotDismissANewerAttempt() async throws {
        let model = try settings()
        model.createPasskey = { _ in ["rawId": .string("test")] }
        CannedFeedURLProtocol.handlers[verify] = (Data("{}".utf8), 403)
        CannedFeedURLProtocol.handlers[methods] = (Data("{}".utf8), 500)
        await register(model)
        let old = try XCTUnwrap(model.recovery.pending())
        XCTAssertTrue(model.needsPasskeyCheck)
        XCTAssertEqual(model.passkeyNotice, .settingsPasskeyRegistrationCheckFailed)
        let resumed = try settings()
        resumed.createPasskey = model.createPasskey
        await resumed.loadMore(.passkey)
        XCTAssertEqual(resumed.passkeyNotice, .settingsPasskeyRegistrationRefused)
        XCTAssertFalse(resumed.needsPasskeyCheck)
        CannedFeedURLProtocol.handlers[verify] = (Data("{}".utf8), 503)
        CannedFeedURLProtocol.handlers[methods] = (Data("{}".utf8), 500)
        await register(resumed)
        XCTAssertThrowsError(try model.recovery.clear(old.id))
        let latest = try XCTUnwrap(resumed.recovery.pending())
        XCTAssertNotEqual(old.id, latest.id)
        XCTAssertFalse(latest.refused)
    }

    func testRefreshStopsAfterOneHundredDistinctPagesWithoutEnablingAnotherCeremony() async throws {
        let model = try settings()
        model.createPasskey = { _ in ["rawId": .string("test")] }
        CannedFeedURLProtocol.handlers[verify] = (Data("{}".utf8), 500)
        CannedFeedURLProtocol.queuedHandlers[methods] = (1 ... 100).map { cursor in
            let data = Data(#"{"results":[],"page_info":{"has_next_page":true,"end_cursor":"page-\#(cursor)"}}"#.utf8)
            return (data, 200, 0)
        }
        await register(model)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(methods), 100)
        XCTAssertTrue(model.needsPasskeyCheck)
        XCTAssertEqual(model.passkeyNotice, .settingsPasskeyRegistrationCheckFailed)
    }

    private func submittedName() throws -> String? {
        let body = try XCTUnwrap(CannedFeedURLProtocol.capturedRequests.first { $0.url.path == verify }?.body)
        let fields = try XCTUnwrap(JSONSerialization.jsonObject(with: Data(body.utf8)) as? [String: Any])
        return fields["name"] as? String
    }
}
