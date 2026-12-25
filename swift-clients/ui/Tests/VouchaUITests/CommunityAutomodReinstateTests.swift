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

    func testAReinstateThatReturnsThePostToTheQueueSaysSo() async throws {
        let message = try await reinstate(applied: true, returned: true)

        XCTAssertEqual(message, UiMessage(.moderationModlogReturnedToQueue))
    }

    private func reinstate(applied: Bool, returned: Bool = false) async throws -> UiMessage? {
        let body = #"{"applied_action":\#(applied),"returned_to_queue":\#(returned)}"#
        CannedFeedURLProtocol.handlers[path] = (Data(body.utf8), 200)
        let viewModel = try CommunityDetailViewModel(client: makeClient(), slug: "builders")
        await viewModel.recordCommunityAutomodFeedback(
            sourceKey: "source-1", outcome: .falsePositive, action: .reinstate
        )
        return viewModel.statusMessage
    }
}
