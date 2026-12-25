import Foundation
import ViewInspector
@testable import VouchaFeatures
import VouchaLocalization
import VouchaModels
import XCTest

@MainActor
final class CommunityApprovedAutomodActionTests: NativeRouteSurfaceViewModelTestCase {
    private let sourceKey = "community_prompt:post-1"
    private let actionsPath = "/api/v1/communities/builders/automod/recent-actions"
    private let english = Locale(identifier: "en")

    private var feedbackPath: String {
        "\(actionsPath)/feedback"
    }

    func testApprovalSaysAutomodApprovedThePostAndNamesTheRule() async throws {
        let viewModel = try await loadActions()

        let row = try XCTUnwrap(viewModel.summary.rows.first)
        let detail = row.localizedDetail(locale: english)
        XCTAssertTrue(detail.hasPrefix("Approve · Approved by automod"), detail)
        XCTAssertTrue(detail.hasSuffix("Rule: Budget questions are welcome"), detail)
        XCTAssertFalse(detail.contains("approve"), detail)
    }

    func testAnActionWithoutRuleTextShowsNoRuleLine() async throws {
        for ruleText in [NSNull(), ""] as [Any] {
            let viewModel = try await loadActions(ruleText: ruleText)

            let row = try XCTUnwrap(viewModel.summary.rows.first)
            XCTAssertFalse(row.localizedDetail(locale: english).contains("Rule:"))
        }
    }

    func testApprovalOffersOnlyTheTwoLabelsAndSaysWhereToRemoveThePost() async throws {
        let viewModel = try await loadActions()

        XCTAssertEqual(viewModel.awaitedLabelState(sourceKey: sourceKey), .approved)
        let controls = CommunityAutomodLabelControls(viewModel: viewModel, sourceKey: sourceKey, state: .approved)
        XCTAssertNoThrow(try controls.inspect().find(
            text: "If it should not be in the community, remove it from the post page."
        ))
        let titles = try controls.inspect().findAll(ViewType.Button.self).map {
            try $0.labelView().text().string()
        }
        XCTAssertEqual(titles, ["Wrong approval", "Correct approval"])
    }

    func testEachApprovalLabelSendsExactlyALabelOnlyBody() async throws {
        let cases: [(CommunityAutomodFeedbackOutcome, String)] = [
            (.falsePositive, "false_positive"), (.truePositive, "true_positive")
        ]
        for (outcome, expected) in cases {
            let viewModel = try await loadActions()
            CannedFeedURLProtocol.handlers[feedbackPath] = (Data("{}".utf8), 200)

            await viewModel.labelAutomodAction(sourceKey: sourceKey, outcome: outcome)

            let request = try XCTUnwrap(CannedFeedURLProtocol.capturedRequests.last { $0.url.path == feedbackPath })
            XCTAssertEqual(request.method, "POST")
            XCTAssertEqual(
                try JSONSerialization.jsonObject(with: Data(XCTUnwrap(request.body).utf8)) as? [String: String],
                ["source_key": sourceKey, "outcome": expected, "action": "label_only"]
            )
        }
    }

    func testALabelledApprovalTakesNoFurtherLabelAndNoActionThatChangesThePost() async throws {
        let viewModel = try await loadActions(feedbackLabel: "true_positive")

        await viewModel.labelAutomodAction(sourceKey: sourceKey, outcome: .falsePositive)

        XCTAssertNil(viewModel.awaitedLabelState(sourceKey: sourceKey))
        XCTAssertTrue(viewModel.takesLabelOnly(sourceKey: sourceKey))
        XCTAssertFalse(CannedFeedURLProtocol.capturedRequests.contains { $0.url.path == feedbackPath })
    }

    private func loadActions(
        ruleText: Any = "Budget questions are welcome", feedbackLabel: String? = nil
    ) async throws -> CommunityDetailViewModel {
        var page = try XCTUnwrap(JSONSerialization.jsonObject(
            with: ApiFixtureLoader.data("web.communities.automod-recent-actions.default")
        ) as? [String: Any])
        var action = try XCTUnwrap((page["automod_actions"] as? [[String: Any]])?.first)
        action["source_key"] = sourceKey
        action["source_type"] = "community_prompt"
        action["current_state"] = "approved"
        action["automod_action"] = "approve"
        action["rule_text"] = ruleText
        action["confidence_score"] = NSNull()
        if let feedbackLabel { action["feedback_label"] = feedbackLabel }
        page["automod_actions"] = [action]
        CannedFeedURLProtocol.handlers[actionsPath] = try (JSONSerialization.data(withJSONObject: page), 200)
        let viewModel = try CommunityDetailViewModel(client: makeClient(), slug: "builders")
        await viewModel.loadCommunityAutomodRecentActions()
        return viewModel
    }
}
