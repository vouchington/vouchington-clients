import Foundation
import ViewInspector
@testable import VouchaFeatures
import VouchaLocalization
import XCTest

extension CommunityDetailActionTests {
    func testModerationTabHydratesAndReloadsVacationDigestPreference() async throws {
        registerCommunityAdminFixtures()
        let path = "/api/v1/communities/builders/moderator-vacation"
        CannedFeedURLProtocol.handlers[path] = (
            Data(#"{"vacation":null,"should_suppress_community_digests_while_on_vacation":true}"#.utf8),
            200
        )
        let viewModel = try CommunityDetailViewModel(
            client: makeClient(),
            slug: "builders",
            initialTab: .moderation
        )

        await viewModel.load()
        XCTAssertTrue(viewModel.suppressCommunityDigestsWhileOnVacation)

        CannedFeedURLProtocol.queuedHandlers[path] = [
            (Data(#"{"should_suppress_community_digests_while_on_vacation":false}"#.utf8), 200, 0),
            (Data(#"{"vacation":null,"should_suppress_community_digests_while_on_vacation":false}"#.utf8), 200, 0)
        ]
        await viewModel.setSuppressCommunityDigestsWhileOnVacation(false)

        XCTAssertFalse(viewModel.suppressCommunityDigestsWhileOnVacation)
        XCTAssertEqual(
            viewModel.statusMessage,
            UiMessage(.nativeSwiftCommunityStatusCommunityDigestsResumed)
        )
    }

    func testSimulationShowsSampleCountsAndClearsPreviousResultOnFailure() async throws {
        let path = "/api/v1/communities/builders/automod/simulate"
        CannedFeedURLProtocol.handlers[path] = try (
            ApiFixtureLoader.data("web.communities.automod-simulate.default"), 200
        )
        let viewModel = try CommunityDetailViewModel(client: makeClient(), slug: "builders")
        await viewModel.simulateCommunityAutomod(promptId: "prompt-1")
        let result = try XCTUnwrap(viewModel.automodSimulation)
        XCTAssertEqual(viewModel.state, .loaded)
        let summary = CommunityAutomodSimulationSummary(result: result)
        XCTAssertNoThrow(try summary.inspect().find(text: "Simulation sample. Posts: 0. Flagged: 0."))
        XCTAssertNoThrow(try summary.inspect().find(text: "Estimate sample. Flagged: 0. Approved: 0."))

        CannedFeedURLProtocol.handlers[path] = (Data(), 500)
        await viewModel.simulateCommunityAutomod(promptId: "prompt-1")
        XCTAssertNil(viewModel.automodSimulation)
        XCTAssertNil(viewModel.statusMessage)
        XCTAssertEqual(viewModel.state, .error(UiMessage(.nativeSwiftCommunityStatusActionFailed)))
    }

    func testAgentPromptAutomodAndVacationActionsCallCommunityEndpoints() async throws {
        registerCommunityAdminFixtures()
        let viewModel = try CommunityDetailViewModel(
            client: makeClient(),
            slug: "builders",
            initialTab: .moderation,
            currentUserId: "user-1",
            isAdministrator: true
        )

        CannedFeedURLProtocol.handlers["/api/v1/communities/builders/agent-prompts"] = (
            ApiFixtureLoader.data("web.communities.agent-prompts.default"), 200
        )
        await viewModel.enableCommunityAiAgent(agentSlug: "mod-bot")
        await viewModel.disableCommunityAiAgent(agentSlug: "mod-bot")
        await viewModel.createCommunityAgentPrompt(
            prompt: "Be concise",
            modelName: "gpt-4.1",
            modelProvider: "openai"
        )
        viewModel.agentPromptWorkspace.selectPrompt("prompt-1")
        viewModel.agentPromptWorkspace.typePrompt("Be precise", for: "prompt-1")
        await viewModel.updateCommunityAgentPrompt(promptId: "prompt-1")
        await viewModel.allocateCommunityAgentPrompt(promptId: "prompt-1")
        await viewModel.deallocateCommunityAgentPrompt(promptId: "prompt-1")
        await viewModel.deleteCommunityAgentPrompt(promptId: "prompt-1")
        CannedFeedURLProtocol.handlers["/api/v1/communities/builders/agent-prompts/prompt-1/test-runs"] = (
            Data(#"{"flagged":false}"#.utf8),
            200
        )
        let flagged = await viewModel.testCommunityAgentPrompt(
            promptId: "prompt-1",
            text: "Please review this post",
            saveForTraining: true,
            expectedFlagged: false
        )
        XCTAssertEqual(flagged, false)
        CannedFeedURLProtocol.handlers["/api/v1/communities/builders/automod/recent-actions/source-1/feedback"] = (
            ApiFixtureLoader.data("web.communities.automod-feedback.create.default"), 200
        )
        await viewModel.recordCommunityAutomodFeedback(
            sourceKey: "source-1",
            outcome: .falsePositive,
            action: .reinstate,
            reasonCode: "ok",
            note: "Reviewed"
        )
        await viewModel.loadCommunityAutomodRecentActions()
        let automodRow = try XCTUnwrap(viewModel.summary.rows.first)
        XCTAssertEqual(automodRow.icon, "exclamationmark.triangle")
        XCTAssertEqual(automodRow.title, "Flagged post")
        XCTAssertEqual(automodRow.detail, "Unpublished · 0.94")
        XCTAssertNil(automodRow.declaredLanguage)
        XCTAssertNil(automodRow.detectedLanguage)
        await viewModel.simulateCommunityAutomod(
            promptId: "prompt-1",
            prompt: "Review the content",
            timeWindowHours: 12,
            limit: 5
        )

        viewModel.selectedTab = .settings
        await viewModel.setModeratorVacation(endsAt: Date(timeIntervalSince1970: 1_000))
        await viewModel.setSuppressCommunityDigestsWhileOnVacation(true)
        await viewModel.clearModeratorVacation()

        XCTAssertTrue(CannedFeedURLProtocol.capturedURLs
            .contains { $0.path == "/api/v1/communities/builders/ai-agents/mod-bot" })
        XCTAssertTrue(CannedFeedURLProtocol.capturedURLs
            .contains { $0.path == "/api/v1/communities/builders/agent-prompts" })
        XCTAssertTrue(CannedFeedURLProtocol.capturedRequests
            .contains { $0.method == "DELETE" && $0.url.path == "/api/v1/communities/builders/agent-prompts/prompt-1" })
        XCTAssertTrue(CannedFeedURLProtocol.capturedRequests
            .contains {
                $0.method == "DELETE" && $0.url
                    .path == "/api/v1/communities/builders/agent-prompts/prompt-1/allocations"
            })
        XCTAssertTrue(CannedFeedURLProtocol.capturedURLs
            .contains { $0.path == "/api/v1/communities/builders/agent-prompts/prompt-1/test-runs" })
        XCTAssertTrue(CannedFeedURLProtocol.capturedURLs
            .contains { $0.path == "/api/v1/communities/builders/automod/recent-actions/source-1/feedback" })
        XCTAssertTrue(CannedFeedURLProtocol.capturedURLs
            .contains { $0.path == "/api/v1/communities/builders/automod/recent-actions" })
        XCTAssertTrue(CannedFeedURLProtocol.capturedURLs
            .contains { $0.path == "/api/v1/communities/builders/automod/simulate" })
        XCTAssertTrue(CannedFeedURLProtocol.capturedURLs
            .contains { $0.path == "/api/v1/communities/builders/moderator-vacation" })
        XCTAssertTrue(CannedFeedURLProtocol.capturedBodies.contains { $0?.contains(#""prompt":"Be concise""#) == true })
        XCTAssertTrue(CannedFeedURLProtocol.capturedBodies.contains { $0?.contains(#""prompt":"Be precise""#) == true })
        XCTAssertTrue(CannedFeedURLProtocol.capturedBodies
            .contains { $0?.contains(#""text":"Please review this post""#) == true })
        XCTAssertTrue(CannedFeedURLProtocol.capturedBodies
            .contains { $0?.contains(#""outcome":"false_positive""#) == true })
        XCTAssertTrue(CannedFeedURLProtocol.capturedBodies
            .contains { $0?.contains(#""action":"reinstate""#) == true })
        XCTAssertTrue(CannedFeedURLProtocol.capturedBodies
            .contains { $0?.contains(#""prompt_id":"prompt-1""#) == true })
        XCTAssertTrue(CannedFeedURLProtocol.capturedBodies.contains {
            $0?.contains(#""should_suppress_community_digests_while_on_vacation":true"#) == true
        })
    }
}
