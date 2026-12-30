import Foundation
import ViewInspector
@testable import VouchaFeatures
import VouchaTestSupport
import XCTest

@MainActor
final class IntegrityPenaltySurfaceTests: XCTestCase {
    func testLedgerAndReviewDueUseIndependentAccountStates() throws {
        let ledger = IntegrityPenaltyLedgerViewModel(service: nil, viewerTier: .administrator)
        let reviews = IntegrityPenaltyReviewViewModel(service: nil, viewerTier: .administrator)
        for (deleted, name, other) in [(false, "Unnamed user", "Deleted user"), (
            true,
            "Deleted user",
            "Unnamed user"
        )] {
            let data = ApiFixtureLoader.data("native.moderation.report-integrity.penalties.review-due")
            let page = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
            var object = try XCTUnwrap((page["results"] as? [[String: Any]])?.first)
            object["user_is_deleted"] = deleted
            var row = try JSONDecoder.vouchaFixtureDecoder.decode(
                IntegrityPenaltyRow.self, from: JSONSerialization.data(withJSONObject: object)
            )
            row.userDisplayName = deleted ? "Former member" : nil
            row.userUsername = deleted ? "former_member" : nil
            row.creatorDisplayName = deleted ? nil : "Former creator"
            row.creatorUsername = deleted ? nil : "former_creator"
            row.creatorIsDeleted = !deleted
            row.revokedAt = Date(timeIntervalSince1970: 1)
            row.revokerDisplayName = deleted ? "Former revoker" : nil
            row.revokerUsername = deleted ? "former_revoker" : nil
            row.revokerIsDeleted = deleted
            reviews.penalties = [row]
            let section = try IntegrityPenaltyReviewSection(viewModel: reviews).inspect()
            XCTAssertNoThrow(try section.find(button: name))

            XCTAssertNoThrow(try section.find(text: other))
            XCTAssertEqual(try section.findAll(ViewType.Text.self).filter { try $0.string() == name }.count, 2)
            let card = try IntegrityPenaltyCard(
                viewModel: ledger, penalty: row, onNavigate: { _ in }, onRequestRevoke: {}
            ).inspect()
            XCTAssertNoThrow(try card.find(button: name))
            XCTAssertNoThrow(try card.find(text: other))
            XCTAssertNoThrow(try card.find(text: name))
            let texts = card.findAll(ViewType.Text.self) + section.findAll(ViewType.Text.self)
            XCTAssertFalse(try texts.contains { try $0.string().lowercased().contains("former") })
        }
    }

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
