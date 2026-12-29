import Foundation
#if canImport(FoundationNetworking)
    import FoundationNetworking
#endif
@testable import VouchaAPI
import VouchaCore
import XCTest

final class AccountChangeErrorCodeTests: XCTestCase {
    private func failure(
        status: Int, code: String?, path: String = "", basePath: String = ""
    ) async throws -> VouchaError {
        let baseURL = try XCTUnwrap(URL(string: "https://voucha.test" + basePath))
        let client = APIClient(config: AppConfig(baseURL: baseURL))
        let response = try XCTUnwrap(HTTPURLResponse(
            url: XCTUnwrap(URL(string: "https://voucha.test" + path)),
            statusCode: status, httpVersion: nil, headerFields: nil
        ))
        let body = try JSONSerialization.data(withJSONObject: code.map { ["code": $0] } ?? [:])
        do {
            try await client.validate(response: response, data: body)
        } catch {
            return try XCTUnwrap(error as? VouchaError)
        }
        throw XCTSkip("Expected a failure")
    }

    func testRemovalCodesAreDecodedOnBadRequestAndForbidden() async throws {
        let last = try await failure(status: 400, code: "LAST_SIGN_IN_METHOD_REMOVAL_FORBIDDEN")
        XCTAssertTrue(last.isLastSignInMethodRemovalForbidden)
        XCTAssertFalse(last.isStaffMfaRequired)
        let staff = try await failure(status: 403, code: "STAFF_MFA_REQUIRED")
        XCTAssertTrue(staff.isStaffMfaRequired)
        XCTAssertEqual(staff.apiStatusCode, 403)
    }

    func testReauthCodeSurvivesUnauthorizedGoneAndForbidden() async throws {
        for status in [401, 410, 403] {
            let error = try await failure(status: status, code: "MFA_REAUTH_REQUIRED")
            XCTAssertTrue(error.isMfaReauthRequired, "status \(status)")
            XCTAssertEqual(error.apiStatusCode, status)
        }
    }

    func testSignInChallengeCodesAreScopedToMFAResponses() async throws {
        for (method, code) in [
            ("totp/verification", "MFA_CODE_INVALID"),
            ("totp/verification", "LOGIN_ATTEMPT_EXPIRED"),
            ("passkeys/authentication/verification", "PASSKEY_VERIFICATION_FAILED")
        ] {
            let error = try await failure(status: 401, code: code, path: "/api/v1/auth/mfa/" + method)
            XCTAssertEqual(error.apiCode, code)
            let unrelated = try await failure(status: 401, code: code, path: "/api/v1/my/identity")
            guard case .unauthorized = unrelated else { return XCTFail("Unrelated 401 changed") }
        }
    }

    func testChallengePathsMatchOnlyTheConfiguredBasePrefix() async throws {
        let endpoint = "/api/v1/auth/mfa/totp/verification"
        for code in ["MFA_CODE_INVALID", "LOGIN_ATTEMPT_EXPIRED"] {
            for prefix in ["/proxy", "/nested/proxy", "/my%20proxy"] {
                let error = try await failure(
                    status: 401, code: code, path: prefix + endpoint, basePath: prefix + "/"
                )
                XCTAssertEqual(error.apiCode, code)
            }
            let other = try await failure(
                status: 401, code: code, path: "/proxy/other" + endpoint, basePath: "/proxy"
            )
            guard case .unauthorized = other else { return XCTFail("Unrelated path matched MFA") }
        }
    }

    func testPlainUnauthorizedAndUnknownCodesAreUnchanged() async throws {
        let plain = try await failure(status: 401, code: nil)
        guard case .unauthorized = plain else { return XCTFail("401 without the code must stay unauthorized") }
        XCTAssertNil(plain.apiCode)
        XCTAssertNil(plain.apiStatusCode)
        let unknown = try await failure(status: 400, code: "SOMETHING_NEW")
        XCTAssertFalse(unknown.isLastSignInMethodRemovalForbidden)
        XCTAssertFalse(unknown.isMfaReauthRequired)
        XCTAssertEqual(unknown.apiStatusCode, 400)
        XCTAssertNil(VouchaError.notFound.apiStatusCode)
    }
}
