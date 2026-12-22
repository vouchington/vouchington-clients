@testable import VouchaCore
@testable import VouchaFeatures
import XCTest

@MainActor
final class IntegrityMutationReconciliationTests: NativeRouteSurfaceViewModelTestCase {
    func testAmbiguousReportDismissReconcilesWithExactGet() async throws {
        let pending = try IntegrityTestSupport.reportFlag()
        let resolved = try IntegrityTestSupport.reportFlag(resolution: "dismissed")
        let service = ReportIntegrityServiceDouble()
        service.dismissResults = [.failure(serverFailure)]
        service.exactResults = [.success(resolved)]
        let viewModel = ReportIntegrityViewModel(service: service, viewerTier: .administrator)
        viewModel.selectedStatus = .all
        viewModel.flags = [pending]

        await viewModel.dismiss(pending)

        XCTAssertEqual(service.dismissCalls, [pending.id])
        XCTAssertEqual(service.exactCalls, [pending.id])
        XCTAssertEqual(viewModel.flags.first?.resolution, .dismissed)
        XCTAssertFalse(viewModel.reconciliationRequiredFlagIds.contains(pending.id))
    }

    func testFailedReportReconciliationCanRetryWithoutSecondMutation() async throws {
        let pending = try IntegrityTestSupport.reportFlag()
        let resolved = try IntegrityTestSupport.reportFlag(resolution: "dismissed")
        let service = ReportIntegrityServiceDouble()
        service.dismissResults = [.failure(serverFailure)]
        service.exactResults = [
            .failure(VouchaError.network(URLError(.timedOut))),
            .success(resolved)
        ]
        let viewModel = ReportIntegrityViewModel(service: service, viewerTier: .administrator)
        viewModel.selectedStatus = .all
        viewModel.flags = [pending]

        await viewModel.dismiss(pending)
        XCTAssertTrue(viewModel.reconciliationRequiredFlagIds.contains(pending.id))
        XCTAssertFalse(viewModel.canResolve(pending))

        await viewModel.reconcile(pending.id)

        XCTAssertEqual(service.dismissCalls, [pending.id])
        XCTAssertEqual(service.exactCalls, [pending.id, pending.id])
        XCTAssertEqual(viewModel.flags.first?.resolution, .dismissed)
    }

    func testDecodingFailureIsAmbiguousAndFlagMutationReconciles() async throws {
        let pending = try IntegrityTestSupport.reportFlag()
        let resolved = try IntegrityTestSupport.reportFlag(resolution: "dismissed")
        let decodingFailure = VouchaError.decodingFailed(.dataCorrupted(.init(
            codingPath: [],
            debugDescription: "truncated response"
        )))
        XCTAssertTrue(integrityMutationIsAmbiguous(decodingFailure))
        let service = ReportIntegrityServiceDouble()
        service.dismissResults = [.failure(decodingFailure)]
        service.exactResults = [.success(resolved)]
        let viewModel = ReportIntegrityViewModel(service: service, viewerTier: .administrator)
        viewModel.selectedStatus = .all
        viewModel.flags = [pending]

        await viewModel.dismiss(pending)

        XCTAssertEqual(service.dismissCalls, [pending.id])
        XCTAssertEqual(service.exactCalls, [pending.id])
        XCTAssertEqual(viewModel.flags.first?.resolution, .dismissed)
    }

    func testRequestTimeoutIsAmbiguousWithoutBroadeningOtherClientErrors() {
        let requestTimeouts: [Error] = [
            VouchaError.api(statusCode: 408, preconditionCode: nil),
            VouchaError.apiMessage(
                statusCode: 408,
                preconditionCode: nil,
                message: "Request timed out."
            )
        ]
        let definiteClientErrors: [Error] = [
            VouchaError.api(statusCode: 400, preconditionCode: nil),
            VouchaError.apiMessage(statusCode: 400, preconditionCode: nil, message: "Bad request."),
            VouchaError.api(statusCode: 409, preconditionCode: nil),
            VouchaError.apiMessage(statusCode: 409, preconditionCode: nil, message: "Conflict.")
        ]

        for error in requestTimeouts {
            XCTAssertTrue(integrityMutationIsAmbiguous(error))
        }
        for error in definiteClientErrors {
            XCTAssertFalse(integrityMutationIsAmbiguous(error))
        }
    }

    func testCapabilityNamesStayIndependent() {
        XCTAssertTrue(IntegrityViewerTier.administrator.canReviewIntegrity)
        XCTAssertTrue(IntegrityViewerTier.administrator.canResolveIntegrityFlag)
        XCTAssertTrue(IntegrityViewerTier.administrator.canApplyIntegrityPenalty)
        XCTAssertTrue(IntegrityViewerTier.administrator.canRevokeIntegrityPenalty)
        XCTAssertFalse(IntegrityViewerTier.siteModerator.canReviewIntegrity)
        XCTAssertFalse(IntegrityViewerTier.siteModerator.canResolveIntegrityFlag)
        XCTAssertFalse(IntegrityViewerTier.siteModerator.canApplyIntegrityPenalty)
        XCTAssertFalse(IntegrityViewerTier.siteModerator.canRevokeIntegrityPenalty)
    }

    private var serverFailure: VouchaError {
        .api(statusCode: 503, preconditionCode: nil)
    }

}
