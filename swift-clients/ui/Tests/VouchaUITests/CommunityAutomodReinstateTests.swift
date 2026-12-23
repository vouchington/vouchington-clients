import Foundation
@testable import VouchaFeatures
import VouchaLocalization
import XCTest

@MainActor
final class CommunityAutomodReinstateTests: NativeRouteSurfaceViewModelTestCase {
    private let path = "/api/v1/communities/builders/automod/recent-actions/source-1/feedback"

    func testAReinstateThatAppliedNothingSaysThePostWasNotReinstated() async throws {
        let message = try await reinstate(applied: false)

        XCTAssertEqual(message, UiMessage(.extractedCommunitiesCommunityAutomodReviewPanelPostNotReinstatedC4a8f631))
    }

    func testAnAppliedReinstateReportsTheSavedLabel() async throws {
        let message = try await reinstate(applied: true)

        XCTAssertEqual(message, UiMessage(.nativeSwiftCommunityStatusRecordedAutomodFeedback))
    }

    private func reinstate(applied: Bool) async throws -> UiMessage? {
        CannedFeedURLProtocol.handlers[path] = (Data(#"{"applied_action":\#(applied)}"#.utf8), 200)
        let viewModel = try CommunityDetailViewModel(client: makeClient(), slug: "builders")
        await viewModel.recordCommunityAutomodFeedback(
            sourceKey: "source-1", outcome: .falsePositive, action: .reinstate
        )
        return viewModel.statusMessage
    }
}
