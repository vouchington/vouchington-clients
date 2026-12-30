import SwiftUI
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
        let completed = accepted ? expectation(description: "Hosted challenge delivered success") : nil
        var successes = 0
        var cancellations = 0
        let view = MFAChallengeView(
            viewModel: model,
            onSuccess: {
                XCTAssertTrue(model.didSucceed)
                successes += 1
                completed?.fulfill()
            },
            onCancel: { cancellations += 1 }
        )
        let appeared = expectation(description: "Challenge mounted")
        let loading = expectation(description: "Challenge rendered pending verification")
        let finished = expectation(description: "Challenge rendered verification result")
        let hosted = HostedChallenge(view: view, appeared: appeared, loading: loading, finished: finished)
        try await ViewHosting.host(hosted) {
            await fulfillment(of: [appeared], timeout: 3)
            CannedFeedURLProtocol.suspendResponse(path: path)
            let submission = Task { await model.submitCode() }
            defer { CannedFeedURLProtocol.releaseResponse(path: path) }
            let suspended = await CannedFeedURLProtocol.waitForSuspendedResponse(path: path)
            XCTAssertTrue(suspended)
            await fulfillment(of: [loading], timeout: 3)
            let cancel = try view.inspect().find(button: "Cancel")
            XCTAssertTrue(cancel.isDisabled())
            XCTAssertThrowsError(try cancel.tap())
            XCTAssertTrue(try view.inspect().find(button: "Use a Passkey").isDisabled())
            XCTAssertEqual(cancellations, 0)
            XCTAssertEqual(successes, 0)
            CannedFeedURLProtocol.releaseResponse(path: path)
            await submission.value
            await fulfillment(of: [finished], timeout: 3)
            XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path), 1)
            XCTAssertEqual(model.didSucceed, accepted)
            if let completed {
                await fulfillment(of: [completed], timeout: 3)
                XCTAssertEqual(successes, 1)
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
}

private struct HostedChallenge: View {
    let view: MFAChallengeView
    let appeared: XCTestExpectation
    let loading: XCTestExpectation
    let finished: XCTestExpectation

    var body: some View {
        view
            .onAppear { appeared.fulfill() }
            .onChange(of: view.viewModel.isLoading) { _, pending in
                (pending ? loading : finished).fulfill()
            }
    }
}
