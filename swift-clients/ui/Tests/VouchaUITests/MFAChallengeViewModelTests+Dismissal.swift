import ViewInspector
@testable import VouchaFeatures
import VouchaTestSupport
import XCTest

extension MFAChallengeViewModelTests {
    func testPendingCodeRejectsCancelUntilVerificationFails() async throws {
        try await checkPendingCode(accepted: false)
    }

    func testPendingCodeCompletesOnceWithoutCancelling() async throws {
        try await checkPendingCode(accepted: true)
    }

    private func checkPendingCode(accepted: Bool) async throws {
        let path = "/api/v1/auth/mfa/totp/verification"
        CannedFeedURLProtocol.reset()
        defer { CannedFeedURLProtocol.reset() }
        CannedFeedURLProtocol.handlers[path] = accepted
            ? (Data("{}".utf8), 200)
            : (Data(#"{"code":"MFA_CODE_INVALID"}"#.utf8), 401)
        CannedFeedURLProtocol.handlers["/api/v1/my/identity"] = (
            PrivateUserTestFixture.identityEnvelope(id: "u1", membershipPlan: "free"), 200
        )
        let model = makeViewModel()
        model.code = "123456"
        var successes = 0
        var cancellations = 0
        let view = MFAChallengeView(
            viewModel: model,
            onSuccess: { successes += 1 },
            onCancel: { cancellations += 1 }
        )
        CannedFeedURLProtocol.suspendResponse(path: path)
        let submission = Task { await model.submitCode() }
        defer { CannedFeedURLProtocol.releaseResponse(path: path) }
        let suspended = await CannedFeedURLProtocol.waitForSuspendedResponse(path: path)
        XCTAssertTrue(suspended)
        let cancel = try view.inspect().find(button: "Cancel")
        XCTAssertTrue(cancel.isDisabled())
        XCTAssertThrowsError(try cancel.tap())
        XCTAssertTrue(try view.inspect().find(button: "Use a Passkey").isDisabled())
        XCTAssertEqual(cancellations, 0)
        XCTAssertEqual(successes, 0)
        CannedFeedURLProtocol.releaseResponse(path: path)
        await submission.value
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 1)
        XCTAssertEqual(model.didSucceed, accepted)
        if accepted {
            try view.inspect().vStack().callOnChange(oldValue: false, newValue: true)
            await model.submitCode()
            XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 1)
            XCTAssertEqual(successes, 1)
            XCTAssertEqual(cancellations, 0)
        } else {
            XCTAssertFalse(try view.inspect().find(button: "Use a Passkey").isDisabled())
            let restored = try view.inspect().find(button: "Cancel")
            XCTAssertFalse(restored.isDisabled())
            try restored.tap()
            XCTAssertEqual(cancellations, 1)
            XCTAssertEqual(successes, 0)
        }
    }
}
