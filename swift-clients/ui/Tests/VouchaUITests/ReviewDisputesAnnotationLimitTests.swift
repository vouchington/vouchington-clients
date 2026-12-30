import Foundation
@testable import VouchaFeatures
import VouchaModels
import XCTest

@MainActor
final class ReviewDisputesAnnotationLimitTests: NativeRouteSurfaceViewModelTestCase {
    private typealias Support = ReviewDisputesTestSupport
    private let disputesPath = "/api/v1/disputes"

    func testResponseLimitCountsUnicodeScalarsAndPreservesAnOverlongDraftForEditing() async throws {
        let (viewModel, dispute) = try await loadedViewModel()
        let exactLimit = String(repeating: "😀", count: 2_000)
        viewModel.setPublicResponseDraft(exactLimit, for: dispute)
        XCTAssertTrue(viewModel.canApprove(dispute))
        viewModel.setPublicResponseDraft(exactLimit + "a", for: dispute)
        XCTAssertFalse(viewModel.canApprove(dispute))
        let before = CannedFeedURLProtocol.capturedRequests.count
        let saved = await viewModel.savePublicResponse(for: dispute)
        XCTAssertFalse(saved)
        await viewModel.approve(dispute)
        XCTAssertEqual(CannedFeedURLProtocol.capturedRequests.count, before)
        XCTAssertEqual(viewModel.publicDraft(for: dispute), exactLimit + "a")
    }

    private func loadedViewModel() async throws -> (ReviewDisputesViewModel, ReviewDispute) {
        CannedFeedURLProtocol.handlers[disputesPath] = (
            Support.staffList([Support.dispute()]), 200
        )
        let viewModel = try ReviewDisputesViewModel(
            client: makeClient(),
            isSignedIn: true,
            isAdministrator: true,
            isSiteModerator: false,
            rerunPollDelay: {}
        )
        await viewModel.load()
        await Support.openDetails(in: viewModel)
        return try (viewModel, XCTUnwrap(viewModel.disputes.first))
    }
}
