import ViewInspector
@testable import VouchaFeatures
import XCTest

@MainActor
final class IntegrityPenaltySurfaceTests: XCTestCase {
    func testReportPenaltyCardRendersFieldsFiltersNavigationAndConfirmation() throws {
        let row = try XCTUnwrap(IntegrityPenaltyTestSupport.reportRows("active").first)
        let service = IntegrityPenaltyServiceDouble()
        let viewModel = IntegrityPenaltyLedgerViewModel(
            service: service,
            viewerTier: .administrator
        )
        viewModel.penalties = [row]
        var path: String?
        let surface = IntegrityPenaltyLedgerSurface(
            viewModel: viewModel,
            onNavigate: { path = $0 }
        )
        let inspection = try surface.inspect()

        for text in ["Active", "Revoked", "All", "Mass report campaign"] {
            XCTAssertNoThrow(try inspection.find(text: text))
        }
        XCTAssertThrowsError(try inspection.find(text: row.id))
        try inspection.find(button: "penalty-recipient").tap()
        XCTAssertEqual(path, "/user/\(row.userId)")

        try inspection.find(button: "Revoke").tap()
        XCTAssertTrue(service.revokeCalls.isEmpty)
        let confirmingSurface = IntegrityPenaltyLedgerSurface(
            viewModel: viewModel,
            pendingRevoke: row
        )
        XCTAssertNoThrow(try confirmingSurface.inspect().find(ViewType.VStack.self).confirmationDialog())
    }

    func testLedgerRendersLoadingEmptyInitialContinuationAndReconcileStates() throws {
        let row = try XCTUnwrap(IntegrityPenaltyTestSupport.reportRows("active").first)
        let viewModel = IntegrityPenaltyLedgerViewModel(
            service: nil,
            viewerTier: .administrator
        )
        viewModel.isLoading = true
        var inspection = try IntegrityPenaltyLedgerSurface(viewModel: viewModel).inspect()
        XCTAssertNoThrow(try inspection.find(text: "Loading integrity records"))

        viewModel.isLoading = false
        inspection = try IntegrityPenaltyLedgerSurface(viewModel: viewModel).inspect()
        XCTAssertNoThrow(try inspection.find(text: "No penalties"))

        viewModel.initialError = .loadFailed
        inspection = try IntegrityPenaltyLedgerSurface(viewModel: viewModel).inspect()
        XCTAssertNoThrow(try inspection.find(button: "Retry"))

        viewModel.initialError = nil
        viewModel.penalties = [row]
        viewModel.hasMore = true
        viewModel.continuationError = .loadMoreFailed
        viewModel.reconciliationRequiredIds = [row.id]
        viewModel.mutationErrors[row.id] = .reconciliationFailed
        inspection = try IntegrityPenaltyLedgerSurface(viewModel: viewModel).inspect()
        XCTAssertNoThrow(try inspection.find(button: "Retry loading more"))
        XCTAssertNoThrow(try inspection.find(button: "Load more"))
        XCTAssertNoThrow(try inspection.find(button: "Reload result"))
    }

}
