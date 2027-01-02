import Foundation
import VouchaCore
@testable import VouchaModels
import XCTest

final class AppleRestoreFailureTests: XCTestCase {
    func testFailureCategoriesNeverIncludeUntrustedDetails() {
        let secret = "user-id signed-transaction-info raw provider text"
        let cases: [(Error, String)] = [
            (VouchaError.api(statusCode: 408, preconditionCode: secret), "network"),
            (VouchaError.network(URLError(.notConnectedToInternet)), "network"),
            (VouchaError.apiMessage(statusCode: 429, preconditionCode: secret, message: secret), "rateLimited"),
            (MembershipPurchaseError.retryLater(statusCode: 503, retryAfter: secret), "unavailable"),
            (VouchaError.apiMessage(statusCode: 403, preconditionCode: secret, message: secret), "verification"),
            (VouchaError.unexpected(secret), "verification"),
            (MembershipPurchaseError.storeUnavailableBeforePayment, "store"),
            (MembershipPurchaseError.unexpectedResponse, "verification"),
            (MembershipPurchaseError.conflictingEvidence, "conflictingEvidence"),
            (AppleRestoreFailure.store, "store"),
            (AppleRestoreFailure.missingAccountToken, "missingAccountToken")
        ]
        for (error, expected) in cases {
            XCTAssertEqual(AppleRestoreFailure(classifying: error)?.rawValue, expected)
        }
        XCTAssertNil(AppleRestoreFailure(classifying: CancellationError()))
        XCTAssertNil(AppleRestoreFailure(classifying: VouchaError.cancelled))
        XCTAssertNil(AppleRestoreFailure(classifying: URLError(.cancelled)))
        XCTAssertNil(AppleRestoreFailure(classifying: VouchaError.network(URLError(.cancelled))))
    }
}
