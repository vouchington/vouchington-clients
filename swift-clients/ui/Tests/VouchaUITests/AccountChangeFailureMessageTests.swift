import Foundation
@testable import VouchaCore
@testable import VouchaFeatures
import VouchaLocalization
import XCTest

@MainActor
final class AccountChangeFailureMessageTests: XCTestCase {
    private let expired = VouchaError.api(statusCode: 410, preconditionCode: "MFA_REAUTH_REQUIRED")
    private let otherSession = VouchaError.forbidden(preconditionCode: "MFA_REAUTH_REQUIRED")

    func testMapperPicksMessagePerCodeAndContext() {
        let removal = AccountChangeFailureMessage.Context.signInMethodRemoval
        let reauth = AccountChangeFailureMessage.Context.providerReAuth
        XCTAssertEqual(
            AccountChangeFailureMessage.key(
                for: VouchaError.api(statusCode: 400, preconditionCode: "LAST_SIGN_IN_METHOD_REMOVAL_FORBIDDEN"),
                context: removal
            ),
            .sharedSignInMethodRemovalLastMethod
        )
        XCTAssertEqual(
            AccountChangeFailureMessage.key(
                for: VouchaError.forbidden(preconditionCode: "ADMINISTRATOR_MFA_REQUIRED"), context: removal
            ),
            .sharedSignInMethodRemovalAdministratorMfa
        )
        XCTAssertEqual(
            AccountChangeFailureMessage.key(for: otherSession, context: removal),
            .sharedReauthConfirmationExpired
        )
        XCTAssertEqual(
            AccountChangeFailureMessage.key(for: expired, context: reauth),
            .sharedReauthConfirmationExpired
        )
        XCTAssertEqual(
            AccountChangeFailureMessage.key(for: otherSession, context: reauth),
            .sharedReauthConfirmationChooseAnotherMethod
        )
        XCTAssertEqual(
            AccountChangeFailureMessage.message(for: expired, context: reauth),
            .message(.sharedReauthConfirmationExpired)
        )
    }

    func testUnknownCodesAndForeignErrorsFallBack() {
        let unknown = VouchaError.api(statusCode: 400, preconditionCode: "SOMETHING_NEW")
        XCTAssertNil(AccountChangeFailureMessage.key(for: unknown, context: .providerReAuth))
        XCTAssertNil(AccountChangeFailureMessage.key(for: URLError(.timedOut), context: .signInMethodRemoval))
        XCTAssertNil(AccountChangeFailureMessage.message(for: unknown, context: .signInMethodRemoval))
    }

    func testDisconnectFailureUsesCodedCopyElseGenericDescription() {
        let viewModel = SettingsViewModel(client: nil)
        let last = VouchaError.api(statusCode: 400, preconditionCode: "LAST_SIGN_IN_METHOD_REMOVAL_FORBIDDEN")
        XCTAssertEqual(viewModel.disconnectErrorMessage(for: last), .message(.sharedSignInMethodRemovalLastMethod))
        XCTAssertEqual(
            viewModel.disconnectErrorMessage(for: VouchaError.unexpected("boom")),
            .verbatim("boom")
        )
    }
}
