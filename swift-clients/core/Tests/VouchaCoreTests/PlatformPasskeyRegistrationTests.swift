#if canImport(AuthenticationServices)
    import Foundation
    @testable import VouchaAPI
    @testable import VouchaAuth
    import VouchaModels
    import XCTest

    @available(iOS 17.4, *)
    final class PlatformPasskeyRegistrationTests: XCTestCase {
        @MainActor
        func testPlatformOptionsPreserveChallengeOwnerAndExcludedCredentials() throws {
            let data = ApiFixtureLoader.data("native.auth.passkeys.registration.options")
            let options = try makeVouchaDecoder().decode(PasskeyRegistrationOptionsResponse.self, from: data).options
            let request = try PlatformPasskeyRegistration.request(options)
            XCTAssertEqual(request.relyingPartyIdentifier, "voucha.ai")
            XCTAssertEqual(request.challenge, Data(repeating: 66, count: 32))
            XCTAssertEqual(request.userID, Data("user-1".utf8))
            XCTAssertEqual(request.displayName, "testuser")
            XCTAssertEqual(request.userVerificationPreference.rawValue, "preferred")
            XCTAssertEqual(
                request.excludedCredentials?.map(\.credentialID),
                [Data("synthetic-existing-credential".utf8)]
            )
        }

        @MainActor
        func testPlatformHonorsNonDefaultUserVerificationPolicies() throws {
            let data = ApiFixtureLoader.data("native.auth.passkeys.registration.options")
            let json = String(decoding: data, as: UTF8.self)
            for policy in ["required", "discouraged"] {
                let updated = json.replacingOccurrences(
                    of: #""userVerification": "preferred""#, with: #""userVerification": "\#(policy)""#
                )
                let options = try makeVouchaDecoder().decode(
                    PasskeyRegistrationOptionsResponse.self, from: Data(updated.utf8)
                ).options
                let request = try PlatformPasskeyRegistration.request(options)
                XCTAssertEqual(request.userVerificationPreference.rawValue, policy)
            }
        }

        @MainActor
        func testPlatformRefusesWrongDomainOrUnsupportedAlgorithm() throws {
            let data = ApiFixtureLoader.data("native.auth.passkeys.registration.options")
            let json = String(decoding: data, as: UTF8.self)
            for (key, replacement) in [("voucha.ai", "other.example"), ("-7", "-35")] {
                let response = try makeVouchaDecoder().decode(
                    PasskeyRegistrationOptionsResponse.self,
                    from: Data(json.replacingOccurrences(of: key, with: replacement).utf8)
                )
                XCTAssertThrowsError(try PlatformPasskeyRegistration.request(response.options))
            }
        }

        @MainActor
        func testProviderResponseMatchesVerificationFixtureAndNeedsAttestation() throws {
            let id = Data("synthetic-new-credential".utf8)
            let json = #"{"type":"webauthn.create","challenge":"QkJCQkJCQkJCQkJCQkJCQkJCQkJCQkJCQkJCQkJCQkI","origin":"https://voucha.ai"}"#
            let data = Data(json.utf8)
            XCTAssertThrowsError(try PlatformPasskeyRegistration.response(id: id, attestation: nil, clientData: data))
            let result = try PlatformPasskeyRegistration.response(
                id: id, attestation: Data("fixture-attestation".utf8), clientData: data
            )
            let request = Endpoint.verifyPasskeyRegistration(
                name: "Device",
                proof: "fixture-registration-proof",
                response: result
            )
            let fixture = try XCTUnwrap(ApiFixtureLoader.swiftRouteFixtures.first {
                $0.id == "native.auth.passkeys.registration.verify"
            })
            XCTAssertEqual(try requestBodyJSON(from: request), fixture.requestBody)
        }

        private struct Credential: PlatformRegistrationCredential {
            let credentialID = Data([1])
            let rawAttestationObject: Data? = Data([2])
            let rawClientDataJSON = Data([3])
        }

        private func options() throws -> PasskeyRegistrationOptions {
            let data = ApiFixtureLoader.data("native.auth.passkeys.registration.options")
            return try makeVouchaDecoder().decode(PasskeyRegistrationOptionsResponse.self, from: data).options
        }

        @MainActor
        func testCompletionClearsDelegatesAndSubsequentAttemptIgnoresPriorController() async throws {
            let options = try options()
            var checkCleanup: (() -> Void)?
            var priorFailure: (() -> Void)?
            let provider = PlatformPasskeyRegistration(
                anchor: { fatalError("Unexpected window request") },
                present: { owner, controller in
                    XCTAssertTrue(controller.delegate === owner)
                    XCTAssertTrue(controller.presentationContextProvider === owner)
                    priorFailure?()
                    checkCleanup = {
                        XCTAssertNil(controller.delegate)
                        XCTAssertNil(controller.presentationContextProvider)
                    }
                    priorFailure = { [weak owner] in
                        owner?.authorizationController(
                            controller: controller,
                            didCompleteWithError: URLError(.cancelled)
                        )
                    }
                    owner.complete(controller, credential: Credential())
                }
            )
            for _ in 0 ..< 2 {
                let result = try await provider.create(options)
                guard case let .string(id) = result["rawId"] else { return XCTFail("Missing credential") }
                XCTAssertEqual(id, "AQ")
                try XCTUnwrap(checkCleanup)()
            }
        }

        @MainActor
        func testConcurrentAttemptRejectedAndCancellationReleasesController() async throws {
            let options = try options()
            let presented = expectation(description: "Controller ready")
            var checkCleanup: (() -> Void)?
            let provider = PlatformPasskeyRegistration(
                anchor: { fatalError("Unexpected window request") },
                present: { owner, controller in
                    guard checkCleanup == nil else {
                        XCTFail("A second controller was presented")
                        owner.complete(controller, credential: nil)
                        return
                    }
                    checkCleanup = {
                        XCTAssertNil(controller.delegate)
                        XCTAssertNil(controller.presentationContextProvider)
                    }
                    presented.fulfill()
                }
            )
            let first = Task { try await provider.create(options) }
            defer { first.cancel() }
            await fulfillment(of: [presented], timeout: 3)
            let check = try XCTUnwrap(checkCleanup)
            do {
                _ = try await provider.create(options)
                XCTFail("Concurrent registration must fail")
            } catch {
                XCTAssertEqual(error as? AccountRegistrationError, .inProgress)
            }
            first.cancel()
            do {
                _ = try await first.value
                XCTFail("A cancelled registration cannot return a credential")
            } catch is CancellationError {}
            check()
        }

        @MainActor
        func testDelegateMapsSystemCancellationAndPropagatesOtherErrors() async throws {
            let options = try options()
            let cancelled = NSError(domain: "com.apple.AuthenticationServices.AuthorizationError", code: 1_001)
            let failure = URLError(.notConnectedToInternet)
            for problem in [cancelled, failure as NSError] {
                let provider = PlatformPasskeyRegistration(
                    anchor: { fatalError("Unexpected window request") },
                    present: { owner, controller in
                        owner.authorizationController(controller: controller, didCompleteWithError: problem)
                    }
                )
                do {
                    _ = try await provider.create(options)
                    XCTFail("Failed authorization returned a credential")
                } catch {
                    if problem === cancelled {
                        XCTAssertTrue(error is CancellationError)
                    } else {
                        XCTAssertEqual(error as NSError, problem)
                    }
                }
            }
        }

        @MainActor
        func testMissingRegistrationCredentialFailsClosed() async throws {
            let provider = PlatformPasskeyRegistration(
                anchor: { fatalError("Unexpected window request") },
                present: { owner, controller in
                    owner.complete(controller, credential: nil)
                }
            )
            do {
                _ = try await provider.create(options())
                XCTFail("Missing credential accepted")
            } catch {
                XCTAssertEqual(error as? AccountRegistrationError, .invalidResponse)
            }
        }
    }
#endif
