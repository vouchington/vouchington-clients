import Foundation
import ViewInspector
@testable import VouchaFeatures
import XCTest

private let noMatches = "No projected matches."
private let simulatePath = "/api/v1/communities/builders/automod/simulate"

extension CommunityDetailActionTests {
    func testSimulationListsFlaggedPostsWithAndWithoutTitleOrExcerpt() async throws {
        CannedFeedURLProtocol.handlers[simulatePath] = try (simulationData(results: """
        [\(post("a", title: "Both title", excerpt: "Both excerpt")),
         \(post("b", title: "", excerpt: "Excerpt alone")),
         \(post("c", title: "Title alone", excerpt: "")),
         \(post("d", title: "Passed title", excerpt: "Passed excerpt", flagged: false))]
        """), 200)
        let viewModel = try CommunityDetailViewModel(client: makeClient(), slug: "builders")

        await viewModel.simulateCommunityAutomod(promptId: "prompt-1")

        let summary = try CommunityAutomodSimulationSummary(result: XCTUnwrap(viewModel.automodSimulation))
        for text in ["Both title", "Both excerpt", "Excerpt alone", "Title alone"] {
            XCTAssertNoThrow(try summary.inspect().find(text: text))
        }
        for text in ["Passed title", "Passed excerpt", noMatches, ""] {
            XCTAssertThrowsError(try summary.inspect().find(text: text))
        }
    }

    func testSimulationSaysThereAreNoMatchesOnlyForARunThatAnswered() async throws {
        CannedFeedURLProtocol.handlers[simulatePath] = try (simulationData(results: "[]"), 200)
        let viewModel = try CommunityDetailViewModel(client: makeClient(), slug: "builders")
        let controls = CommunityAgentAndAutomodControls(viewModel: viewModel, isSignedIn: true, showSignIn: {})
        XCTAssertThrowsError(try controls.inspect().find(text: noMatches))

        await viewModel.simulateCommunityAutomod(promptId: "prompt-1")
        XCTAssertNoThrow(try controls.inspect().find(text: noMatches))

        CannedFeedURLProtocol.handlers[simulatePath] = (Data(), 500)
        await viewModel.simulateCommunityAutomod(promptId: "prompt-1")
        XCTAssertThrowsError(try controls.inspect().find(text: noMatches))
    }

    func testChoosingAnotherRuleDropsTheResultAndALateAnswer() async throws {
        let answer = try simulationData(results: "[]")
        CannedFeedURLProtocol.handlers[simulatePath] = (answer, 200)
        let viewModel = try CommunityDetailViewModel(client: makeClient(), slug: "builders")
        await viewModel.simulateCommunityAutomod(promptId: "prompt-1")
        viewModel.chooseSimulationRule(" prompt-1 ")
        XCTAssertNotNil(viewModel.automodSimulation)
        viewModel.chooseSimulationRule("prompt-2")
        XCTAssertNil(viewModel.automodSimulation)

        for (status, choosesAgain) in [(200, false), (500, false), (200, true), (500, true)] {
            CannedFeedURLProtocol.queuedHandlers[simulatePath] = [(answer, status, 0.05)]
            let run = Task { await viewModel.simulateCommunityAutomod(promptId: "prompt-1") }
            while viewModel.state != .loading {
                await Task.yield()
            }
            viewModel.chooseSimulationRule("prompt-2")
            if choosesAgain {
                viewModel.chooseSimulationRule("prompt-1")
            }
            await run.value

            XCTAssertNil(viewModel.automodSimulation)
            XCTAssertNil(viewModel.statusMessage)
            XCTAssertEqual(viewModel.state, .loaded)
        }
    }

    func testEditingTheTextHoursOrLimitDropsTheResultAndALateAnswer() async throws {
        let answer = try simulationData(results: "[]")
        let viewModel = try CommunityDetailViewModel(client: makeClient(), slug: "builders")
        let controls = CommunityAgentAndAutomodControls(viewModel: viewModel, isSignedIn: true, showSignIn: {})

        for field in ["text", "hours", "limit"] {
            let edit = {
                try controls.inspect()
                    .find(viewWithAccessibilityIdentifier: "community-automod-simulation-\(field)")
                    .callOnChange(oldValue: "1", newValue: "2")
            }
            CannedFeedURLProtocol.handlers[simulatePath] = (answer, 200)
            await viewModel.simulateCommunityAutomod(promptId: "prompt-1")
            XCTAssertNotNil(viewModel.automodSimulation)
            try edit()
            XCTAssertNil(viewModel.automodSimulation)
            XCTAssertNil(viewModel.statusMessage)

            CannedFeedURLProtocol.queuedHandlers[simulatePath] = [(answer, 200, 0.05)]
            let run = Task { await viewModel.simulateCommunityAutomod(promptId: "prompt-1") }
            while viewModel.state != .loading {
                await Task.yield()
            }
            try edit()
            await run.value

            XCTAssertNil(viewModel.automodSimulation)
            XCTAssertEqual(viewModel.state, .loaded)
        }
    }

    func testChangingTabsOrWritingTheRuleDropsItsResult() async throws {
        let rules = "/api/v1/communities/builders/agent-prompts"
        CannedFeedURLProtocol.handlers[simulatePath] = try (simulationData(results: "[]"), 200)
        let listed = try ApiFixtureLoader.data("web.communities.agent-prompts.default")
        CannedFeedURLProtocol.handlers[rules] = (listed, 200)
        CannedFeedURLProtocol.handlers[rules + "/prompt-1"] = (Data("{}".utf8), 200)
        let viewModel = try CommunityDetailViewModel(
            client: makeClient(),
            slug: "builders",
            initialTab: .moderation,
            currentUserId: "user-1",
            isAdministrator: true
        )
        await viewModel.agentPromptWorkspace.reload()

        await viewModel.simulateCommunityAutomod(promptId: "prompt-1")
        XCTAssertNotNil(viewModel.automodSimulation)
        viewModel.selectedTab = .posts
        XCTAssertNil(viewModel.automodSimulation)
        XCTAssertNil(viewModel.statusMessage)
        viewModel.selectedTab = .moderation

        await viewModel.simulateCommunityAutomod(promptId: "prompt-1")
        XCTAssertNotNil(viewModel.automodSimulation)
        viewModel.agentPromptWorkspace.selectPrompt("prompt-1")
        viewModel.agentPromptWorkspace.typePrompt("Updated", for: "prompt-1")
        await viewModel.updateCommunityAgentPrompt(promptId: "prompt-1")
        XCTAssertNil(viewModel.automodSimulation)

        await viewModel.simulateCommunityAutomod(promptId: "prompt-1")
        XCTAssertNotNil(viewModel.automodSimulation)
        await viewModel.deleteCommunityAgentPrompt(promptId: "prompt-1")
        XCTAssertNil(viewModel.automodSimulation)
    }

    private func simulationData(results: String) throws -> Data {
        let fixture = try ApiFixtureLoader.data("web.communities.automod-simulate.default")
        var body = try XCTUnwrap(JSONSerialization.jsonObject(with: fixture) as? [String: Any])
        body["results"] = try JSONSerialization.jsonObject(with: Data(results.utf8))
        return try JSONSerialization.data(withJSONObject: body)
    }

    private func post(_ id: String, title: String, excerpt: String, flagged: Bool = true) -> String {
        """
        {"post_id":"\(id)","title":"\(title)","content_excerpt":"\(excerpt)","flagged":\(flagged),
         "post_type":"text","approved_at":"2026-07-01T00:00:00Z",
         "declared_language":null,"lingua_rs_detected_language":null}
        """
    }
}
