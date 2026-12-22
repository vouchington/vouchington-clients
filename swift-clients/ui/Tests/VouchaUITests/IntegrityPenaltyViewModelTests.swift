@testable import VouchaCore
@testable import VouchaFeatures
import VouchaModels
import XCTest

@MainActor
final class IntegrityPenaltyViewModelTests: NativeRouteSurfaceViewModelTestCase {
    func testAmbiguousRevokeReconcilesExactPenaltyBeforeUnlocking() async throws {
        let active = try XCTUnwrap(IntegrityPenaltyTestSupport.reportRows("active").first)
        let revoked = try IntegrityPenaltyTestSupport.revokedReportRow()
        let service = IntegrityPenaltyServiceDouble()
        service.revokeResults = [.failure(VouchaError.api(statusCode: 503, preconditionCode: nil))]
        service.exactResults = [.success(revoked)]
        let viewModel = IntegrityPenaltyLedgerViewModel(
            service: service,
            viewerTier: .administrator
        )
        viewModel.selectedStatus = .all
        viewModel.penalties = [active]

        await viewModel.revoke(active)

        XCTAssertEqual(service.revokeCalls, [active.id])
        XCTAssertEqual(service.exactCalls, [active.id])
        XCTAssertNotNil(viewModel.penalties.first?.revokedAt)
        XCTAssertFalse(viewModel.mutatingPenaltyIds.contains(active.id))
        XCTAssertFalse(viewModel.reconciliationRequiredIds.contains(active.id))
    }

    func testReportLedgerPaginatesDeduplicatesAndPreservesRowsAfterFailure() async throws {
        let first = try IntegrityPenaltyTestSupport.reportRows("default")
        let second = try IntegrityPenaltyTestSupport.reportRows("page-2")
        let service = IntegrityPenaltyServiceDouble()
        service.pages = [
            .success(IntegrityPenaltyTestSupport.page(first, hasMore: true, cursor: "opaque+cursor")),
            .failure(VouchaError.unexpected("continuation failed")),
            .success(IntegrityPenaltyTestSupport.page([first[0], second[0]]))
        ]
        let viewModel = IntegrityPenaltyLedgerViewModel(
            service: service,
            viewerTier: .administrator
        )

        await viewModel.load()
        await viewModel.loadMore()
        XCTAssertEqual(viewModel.penalties.map(\.id), first.map(\.id))
        XCTAssertEqual(viewModel.continuationError, .loadMoreFailed)

        await viewModel.loadMore()
        XCTAssertEqual(Set(viewModel.penalties.map(\.id)), Set([first[0].id, second[0].id]))
        XCTAssertEqual(service.calls[1].1, "opaque+cursor")
        XCTAssertEqual(service.calls[1].2, 25)
    }

    func testRevokeUsesAuthoritativeResponseAndPreventsRepeat() async throws {
        let active = try XCTUnwrap(IntegrityPenaltyTestSupport.reportRows("active").first)
        let revoked = try IntegrityPenaltyTestSupport.revokedReportRow()
        let service = IntegrityPenaltyServiceDouble()
        service.revokeResults = [.success(revoked)]
        let viewModel = IntegrityPenaltyLedgerViewModel(
            service: service,
            viewerTier: .administrator
        )
        viewModel.penalties = [active]

        await viewModel.revoke(active)
        await viewModel.revoke(active)

        XCTAssertTrue(viewModel.penalties.isEmpty)
        XCTAssertEqual(service.revokeCalls.count, 1)
    }

    func testOnlyAdministratorsCanLoadOrRevokePenalties() async throws {
        let active = try XCTUnwrap(IntegrityPenaltyTestSupport.reportRows("active").first)
        for tier in [
            IntegrityViewerTier.anonymous,
            .member,
            .siteModerator,
            .customerSupport
        ] {
            let service = IntegrityPenaltyServiceDouble()
            let viewModel = IntegrityPenaltyLedgerViewModel(service: service, viewerTier: tier)
            viewModel.penalties = [active]
            await viewModel.load()
            await viewModel.revoke(active)
            XCTAssertTrue(service.calls.isEmpty)
            XCTAssertTrue(service.revokeCalls.isEmpty)
        }
    }
}
