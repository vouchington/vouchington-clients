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
    }
#endif
