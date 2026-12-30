import Foundation
import ViewInspector
@testable import VouchaAPI
@testable import VouchaFeatures
import XCTest

@MainActor
final class SettingsIdentityResumeTests: NativeRouteSurfaceViewModelTestCase, CompleteSettingsResponseSeeding {
    private let path = "/api/v1/my/identity-verification/session-url"

    func testOnlyAnExplicitPendingMemberRequestOpensTheVerificationDestination() async throws {
        let model = try await ready()
        let surface = SettingsSurface(viewModel: model)
        XCTAssertTrue(requests.isEmpty)
        XCTAssertNoThrow(try surface.identitySection.inspect().find(button: "Continue Verification"))
        var opened: [URL] = []
        await model.resumeVerification {
            opened.append($0)
            return true
        }
        XCTAssertEqual(opened.map(\.absoluteString), ["https://verify.stripe.com/vs_test"])
        XCTAssertEqual(requests.count, 1)
        XCTAssertEqual(requests.first?.method, "POST")
        XCTAssertNil(requests.first?.body)
        XCTAssertFalse(model.identityResume.failed)

        CannedFeedURLProtocol.handlers["/api/v1/my/identity"] = (PrivateUserTestFixture.identityEnvelope(), 200)
        await model.load()
        XCTAssertThrowsError(try surface.identitySection.inspect().find(button: "Continue Verification"))
        await model.resumeVerification { _ in
            XCTFail("Verified members cannot resume")
            return true
        }
        XCTAssertEqual(requests.count, 1)
    }

    func testUnsignedSessionCannotResumeEvenWithPendingIdentityData() async throws {
        let model = try await ready(client: makeClient())
        XCTAssertFalse(model.canShowVerification)
        await model.resumeVerification { _ in
            XCTFail("No session")
            return true
        }
        XCTAssertTrue(requests.isEmpty)
    }

    func testRejectedLocationsAndServerFailureOnlyShowTheLocalizedError() async throws {
        let model = try await ready()
        for raw in [
            "http://verify.stripe.com/not-secure", "https://verify.stripe.com.invalid/not-stripe",
            "https://verify.stripe.com:8443/port", "https://user@verify.stripe.com/user",
            "https://user:password@verify.stripe.com/credentials", "relative", "https://checkout.stripe.com/pay"
        ] {
            let reply = try JSONEncoder().encode(["url": raw])
            CannedFeedURLProtocol.requestHandlers["POST \(path)"] = (reply, 200)
            await model.resumeVerification { _ in
                XCTFail("Unexpected browser request")
                return true
            }
            XCTAssertTrue(model.identityResume.failed)
        }
        CannedFeedURLProtocol.requestHandlers["POST \(path)"] = (Data("{}".utf8), 409)
        await model.resumeVerification { _ in
            XCTFail("Request failed")
            return true
        }
        let surface = SettingsSurface(viewModel: model)
        XCTAssertNoThrow(try surface.identitySection.inspect().find(text: "Failed to retrieve verification session."))
        XCTAssertFalse(try surface.identitySection.inspect().find(button: "Continue Verification").isDisabled())
    }

    func testContinueButtonPostsAndRendersFailureOnRefusal() async throws {
        let model = try await ready()
        CannedFeedURLProtocol.requestHandlers["POST \(path)"] = (Data("{}".utf8), 409)
        let surface = SettingsSurface(viewModel: model)
        try surface.identitySection.inspect().find(button: "Continue Verification").tap()
        await waitForAccountConfirmationState { model.identityResume.failed }
        XCTAssertEqual(requests.count, 1)
        XCTAssertNoThrow(try surface.identitySection.inspect().find(text: "Failed to retrieve verification session."))
    }

    func testRejectedBrowserLaunchCanBeRetried() async throws {
        let model = try await ready()
        await model.resumeVerification { _ in false }
        XCTAssertTrue(model.identityResume.failed)
        await model.resumeVerification { _ in true }
        XCTAssertFalse(model.identityResume.failed)
        XCTAssertEqual(requests.count, 2)
    }

    func testAccountFenceDuringRequestSuppressesLateUrlAndDuplicateRequests() async throws {
        let model = try await ready()
        CannedFeedURLProtocol.suspendResponse(path: path)
        defer { CannedFeedURLProtocol.releaseResponse(path: path) }
        let running = Task {
            await model.resumeVerification { _ in
                XCTFail("Stale account")
                return true
            }
        }
        let waiting = await CannedFeedURLProtocol.waitForSuspendedResponse(path: path)
        XCTAssertTrue(waiting)
        await model.resumeVerification { _ in
            XCTFail("Duplicate")
            return true
        }
        XCTAssertEqual(requests.count, 1)
        model.client?.fenceSessionRequests()
        CannedFeedURLProtocol.releaseResponse(path: path)
        await running.value
        XCTAssertFalse(model.canShowVerification)
        XCTAssertFalse(model.identityResume.failed)
        XCTAssertNil(model.identityResume.attempt)
    }

    private var requests: [CannedFeedURLProtocol.CapturedRequest] {
        CannedFeedURLProtocol.capturedRequests.filter { $0.url.path == path }
    }

    private func ready(client: APIClient? = nil) async throws -> SettingsViewModel {
        seedSettingsResponses()
        CannedFeedURLProtocol.handlers["/api/v1/my/identity"] = (
            PrivateUserTestFixture.identityEnvelope(verificationStatus: "identity_pending"), 200
        )
        CannedFeedURLProtocol.requestHandlers["POST \(path)"] = (
            ApiFixtureLoader.data("native.my.identity-verification.session-url"), 200
        )
        let model = try SettingsViewModel(client: client ?? makeFreshAccountSettingsTestClient())
        await model.load()
        XCTAssertEqual(model.identity?.verificationStatus, "identity_pending")
        return model
    }
}
