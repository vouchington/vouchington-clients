import Foundation
@testable import VouchaAPI
import VouchaAuth
@testable import VouchaFeatures
import VouchaLocalization
import VouchaModels
import VouchaTestSupport
import XCTest

@MainActor
final class PasskeyRegistrationTests: NativeRouteSurfaceViewModelTestCase {
    private let options = "/api/v1/auth/passkeys/registration/options"
    private let verify = "/api/v1/auth/passkeys/registration/verify"

    private func registration(
        cookies: HTTPCookieStorage? = URLSessionConfiguration.ephemeral.httpCookieStorage
    ) throws -> FreshAccountConfirmationViewModel {
        CannedFeedURLProtocol.handlers[options] = (
            ApiFixtureLoader.data("native.auth.passkeys.registration.options"),
            200
        )
        CannedFeedURLProtocol.handlers[verify] = (
            ApiFixtureLoader.data("native.auth.passkeys.registration.verify"),
            200
        )
        return try FreshAccountConfirmationViewModel(client: makeFreshAccountSettingsTestClient(cookieStorage: cookies))
    }

    func testDelayedVerificationCannotStartAnExpiredSystemPrompt() async throws {
        let client = try registration().service.client
        CannedFeedURLProtocol.handlers["/api/v1/auth/re-auth/methods"] = (
            Data(#"{"has_email":false,"has_passkey":false,"has_totp":true,"providers":[],"proof_ttl_seconds":30}"#
                .utf8),
            200
        )
        var clock = ContinuousClock.now
        let model = FreshAccountConfirmationViewModel(client: client, proofNow: { clock })
        let task = Task {
            try await model.registerPasskey(name: nil, expectedSessionEpoch: client.sessionEpoch) { _ in
                XCTFail("Proof expired before credential creation")
                return ["rawId": "synthetic"]
            }
        }
        await waitForAccountConfirmationState { model.methods != nil }
        let seconds = try XCTUnwrap(model.methods?.proofTtlSeconds)
        await model.verifyOperation {
            clock = clock.advanced(by: .seconds(seconds))
            return "delayed-proof"
        }
        do {
            _ = try await task.value
            XCTFail("Expected an expired proof")
        } catch AccountConfirmationError.invalidProof {}
        XCTAssertNil(model.unusedRegistration)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(verify), 0)
    }

    func testOnlyAnUnsentUnexpiredConfirmationCanSurvivePlatformCancellation() async throws {
        for (elapsed, rollback) in [(29, 0), (30, 0), (31, 3_600), (31, 28)] {
            let client = try registration().service.client
            let methods = "/api/v1/auth/re-auth/methods"
            CannedFeedURLProtocol.handlers[methods] = (
                Data(#"{"has_email":false,"has_passkey":false,"has_totp":true,"providers":[],"proof_ttl_seconds":30}"#
                    .utf8),
                200
            )
            var clock = ContinuousClock.now
            var wallClock = Date(timeIntervalSince1970: 7_200)
            let model = FreshAccountConfirmationViewModel(
                client: client, proofNow: { clock }, now: { wallClock }
            )
            let epoch = client.sessionEpoch
            let first = Task {
                try await model.registerPasskey(name: nil, expectedSessionEpoch: epoch) { _ -> [String: String] in
                    throw CancellationError()
                }
            }
            await waitForAccountConfirmationState { model.methods != nil }
            model.usingEmail = false
            model.code = "123456"
            await model.verifyCode()
            do {
                _ = try await first.value
                XCTFail("Expected platform cancellation")
            } catch is CancellationError {}
            let before = CannedFeedURLProtocol.capturedPathCount(methods)
            let beforePrompt = elapsed == 31 ? 29 : elapsed
            clock = clock.advanced(by: .seconds(beforePrompt))
            wallClock.addTimeInterval(TimeInterval(beforePrompt))
            let sent = CannedFeedURLProtocol.capturedPathCount(verify)
            let previous = model.generation
            let second = Task {
                try await model.registerPasskey(name: nil, expectedSessionEpoch: epoch) { _ in
                    if elapsed == 31 {
                        wallClock.addTimeInterval(-TimeInterval(rollback))
                        clock = clock.advanced(by: .seconds(2))
                    }
                    return ["rawId": "synthetic"]
                }
            }
            await waitForAccountConfirmationState { model.isPresented || model.generation != previous }
            if model.isPresented {
                await waitForAccountConfirmationState { model.methods != nil }
                model.usingEmail = false
                model.code = "123456"
                await model.verifyCode()
            }
            if elapsed == 31 {
                do {
                    _ = try await second.value
                    XCTFail("Expected expiration during platform prompt")
                } catch AccountConfirmationError.invalidProof {}
                XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(verify), sent)
            } else {
                _ = try await second.value
            }
            XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(methods), before + (elapsed == 30 ? 1 : 0))
            XCTAssertNil(model.unusedRegistration)
        }
    }

    func testConfirmationPrecedesOptionsAndProofOnlyGoesToVerification() async throws {
        let model = try registration()
        let epoch = model.service.client.sessionEpoch
        let task = Task {
            try await model.registerPasskey(name: "Device", expectedSessionEpoch: epoch) { options in
                XCTAssertEqual(options.relyingParty.id, "voucha.ai")
                XCTAssertEqual(options.user.displayName, "testuser")
                XCTAssertEqual(options.pubKeyCredParams.map(\.alg), [-8, -7, -257])
                XCTAssertEqual(options.authenticatorSelection?.residentKey, "preferred")
                return ["rawId": "synthetic"]
            }
        }
        await waitForAccountConfirmationState { model.methods != nil }
        XCTAssertEqual(model.descriptionKey, .extractedMyPasskeyManagerAddPasskeyFfc92f64)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(options), 0)
        model.usingEmail = false
        model.code = "123456"
        await model.verifyCode()
        let saved = try await task.value
        XCTAssertEqual(saved.name, "Device")
        XCTAssertEqual(saved.isBackedUp, true)
        let requests = CannedFeedURLProtocol.capturedRequests
        let start = try XCTUnwrap(requests.first { $0.url.path == options }?.body)
        XCTAssertEqual(try JSONDecoder().decode([String: String].self, from: Data(start.utf8)), [:])
        let body = try XCTUnwrap(requests.first { $0.url.path == verify }?.body)
        let json = try XCTUnwrap(JSONSerialization.jsonObject(with: Data(body.utf8)) as? [String: Any])
        XCTAssertEqual(json["re_auth_token"] as? String, "fresh-settings-proof")
        XCTAssertEqual(json["response"] as? [String: String], ["rawId": "synthetic"])
    }

    func testVerificationAcceptsSameAccountRotationButRejectsReplacement() async throws {
        for replace in [false, true] {
            let cookies = try XCTUnwrap(URLSessionConfiguration.ephemeral.httpCookieStorage)
            let model = try registration(cookies: cookies)
            let client = model.service.client
            let epoch = client.sessionEpoch
            let original = try XCTUnwrap(client.accountConfirmationContext())
            CannedFeedURLProtocol.suspendResponse(path: verify)
            let task = Task {
                try await model.registerPasskey(name: nil, expectedSessionEpoch: epoch) { _ in
                    ["rawId": "synthetic"]
                }
            }
            await waitForAccountConfirmationState { model.methods != nil }
            model.usingEmail = false
            model.code = "123456"
            await model.verifyCode()
            let suspended = await CannedFeedURLProtocol.waitForSuspendedResponse(path: verify)
            XCTAssertTrue(suspended)
            if replace {
                client.fenceSessionRequests()
            } else {
                for name in ["dt", "st"] {
                    try cookies.setCookie(XCTUnwrap(HTTPCookie(properties: [
                        .name: name, .value: "rotated-\(name)", .domain: "localhost", .path: "/"
                    ])))
                }
                XCTAssertNotEqual(original, client.accountConfirmationContext())
                XCTAssertEqual(epoch, client.sessionEpoch)
            }
            CannedFeedURLProtocol.releaseResponse(path: verify)
            do {
                let saved = try await task.value
                XCTAssertFalse(replace)
                XCTAssertEqual(saved.name, "Device")
            } catch AccountConfirmationError.contextChanged where replace {
            } catch is CancellationError where replace {}
        }
    }

    func testCancelledConfirmationNeverBeginsRegistration() async throws {
        let model = try registration()
        let task = Task {
            try await model.registerPasskey(name: nil, expectedSessionEpoch: model.service.client.sessionEpoch) { _ in
                XCTFail("Unexpected ceremony")
                return ["rawId": "synthetic"]
            }
        }
        await waitForAccountConfirmationState { model.isPresented }
        model.cancel()
        do {
            _ = try await task.value
            XCTFail("Cancellation must end registration")
        } catch is CancellationError {}
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(options), 0)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(verify), 0)
    }

    func testCancelledCeremonyDiscardsTheFreshProof() async throws {
        let model = try registration()
        let epoch = model.service.client.sessionEpoch
        await confirmAccountChange(model) {
            do {
                _ = try await model.registerPasskey(name: nil, expectedSessionEpoch: epoch) { _ -> [String: String] in
                    throw CancellationError()
                }
                XCTFail("Cancelled ceremony must end registration")
            } catch is CancellationError {
            } catch {
                XCTFail("Unexpected registration failure")
            }
        }
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(options), 1)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(verify), 0)
        XCTAssertFalse(model.isPresented)
    }

    func testChangedAccountDuringCeremonyNeverVerifies() async throws {
        let model = try registration()
        let client = model.service.client
        await confirmAccountChange(model) {
            do {
                _ = try await model.registerPasskey(name: nil, expectedSessionEpoch: client.sessionEpoch) { _ in
                    client.fenceSessionRequests()
                    return ["rawId": "synthetic"]
                }
                XCTFail("Account change must end registration")
            } catch AccountConfirmationError.contextChanged {
            } catch {
                XCTFail("Unexpected registration failure")
            }
        }
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(options), 1)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(verify), 0)
    }

    func testRefusedProofNeverReplaysVerification() async throws {
        let model = try registration()
        CannedFeedURLProtocol.handlers[verify] = (ApiFixtureLoader.data("native.auth.totp.remove.refused"), 403)
        await confirmAccountChange(model) {
            do {
                _ = try await model
                    .registerPasskey(name: nil, expectedSessionEpoch: model.service.client.sessionEpoch) { _ in
                        ["rawId": "synthetic"]
                    }
                XCTFail("Refusal must end registration")
            } catch {
                XCTAssertEqual(
                    AccountChangeFailureMessage.key(for: error, context: .signInMethodRemoval),
                    .sharedReauthConfirmationExpired
                )
            }
        }
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(verify), 1)
    }
}
