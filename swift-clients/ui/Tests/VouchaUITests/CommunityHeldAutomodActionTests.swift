import Foundation
import ViewInspector
@testable import VouchaFeatures
import VouchaLocalization
import VouchaModels
import XCTest

@MainActor
final class CommunityHeldAutomodActionTests: NativeRouteSurfaceViewModelTestCase {
    private let sourceKey = "agent_moderation:post-1"
    private let actionsPath = "/api/v1/communities/builders/automod/recent-actions"

    private var feedbackPath: String {
        "\(actionsPath)/feedback"
    }

    func testHeldActionWaitsForApprovalAndOffersOnlyTheTwoLabels() async throws {
        let viewModel = try await loadActions(state: "held")

        let row = try XCTUnwrap(viewModel.summary.rows.first)
        XCTAssertTrue(row.localizedDetail(locale: Locale(identifier: "en")).contains("Waiting for approval"))
        XCTAssertEqual(viewModel.awaitedLabelState(sourceKey: row.id), .held)
        let controls = CommunityAutomodLabelControls(viewModel: viewModel, sourceKey: row.id, state: .held)
        XCTAssertNoThrow(try controls.inspect().find(text: "Approve or reject it in the post queue."))
        let titles = try controls.inspect().findAll(ViewType.Button.self).map {
            try $0.labelView().text().string()
        }
        XCTAssertEqual(titles, ["Wrong hold", "Correct hold"])
    }

    func testEachHoldLabelSendsLabelOnly() async throws {
        let cases: [(CommunityAutomodFeedbackOutcome, String)] = [
            (.falsePositive, "false_positive"), (.truePositive, "true_positive")
        ]
        for (outcome, expected) in cases {
            let viewModel = try await loadActions(state: "held")
            CannedFeedURLProtocol.handlers[feedbackPath] = (Data("{}".utf8), 200)

            await viewModel.labelAutomodAction(sourceKey: sourceKey, outcome: outcome)

            let request = try XCTUnwrap(CannedFeedURLProtocol.capturedRequests.last { $0.url.path == feedbackPath })
            let body = try XCTUnwrap(
                JSONSerialization.jsonObject(with: Data(XCTUnwrap(request.body).utf8)) as? [String: Any]
            )
            XCTAssertEqual(body["source_key"] as? String, sourceKey)
            XCTAssertEqual(body["outcome"] as? String, expected)
            XCTAssertEqual(body["action"] as? String, "label_only")
            XCTAssertEqual(viewModel.statusMessage, UiMessage(.nativeSwiftCommunityStatusRecordedAutomodFeedback))
        }
    }

    func testOtherAndAlreadyLabelledActionsTakeNoHoldLabel() async throws {
        for (state, label) in [("rejected", nil), ("held", "true_positive")] {
            let viewModel = try await loadActions(state: state, feedbackLabel: label)

            await viewModel.labelAutomodAction(sourceKey: sourceKey, outcome: .truePositive)

            XCTAssertNil(viewModel.awaitedLabelState(sourceKey: sourceKey))
            XCTAssertFalse(CannedFeedURLProtocol.capturedRequests.contains { $0.url.path == feedbackPath })
        }
    }

    func testUnknownStateShowsItsRawValue() async throws {
        let viewModel = try await loadActions(state: "quarantined")

        let row = try XCTUnwrap(viewModel.summary.rows.first)
        XCTAssertTrue(row.localizedDetail(locale: Locale(identifier: "en")).contains("quarantined"))
    }

    private func loadActions(state: String, feedbackLabel: String? = nil) async throws -> CommunityDetailViewModel {
        var page = try XCTUnwrap(JSONSerialization.jsonObject(
            with: ApiFixtureLoader.data("web.communities.automod-recent-actions.default")
        ) as? [String: Any])
        var action = try XCTUnwrap((page["automod_actions"] as? [[String: Any]])?.first)
        action["current_state"] = state
        if let feedbackLabel { action["feedback_label"] = feedbackLabel }
        page["automod_actions"] = [action]
        CannedFeedURLProtocol.handlers[actionsPath] = try (JSONSerialization.data(withJSONObject: page), 200)
        let viewModel = try CommunityDetailViewModel(client: makeClient(), slug: "builders")
        await viewModel.loadCommunityAutomodRecentActions()
        return viewModel
    }
}
