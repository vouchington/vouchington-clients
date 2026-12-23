import Foundation
import ViewInspector
@testable import VouchaFeatures
import VouchaModels
import XCTest

@MainActor
final class CommunityRuleActionViewTests: NativeRouteSurfaceViewModelTestCase {
    private let rulesPath = "/api/v1/communities/builders/agent-prompts"

    func testRuleWithoutTextPermissionChangesOnlyItsAction() async throws {
        let parent = try await loadRules(action: "record_only", canEditText: false)
        parent.agentPromptWorkspace.draftPrompt = "Rewritten rule"
        XCTAssertFalse(parent.canUpdateAgentPrompt("prompt-1"))
        parent.agentPromptWorkspace.editedAction = .unpublish
        CannedFeedURLProtocol.handlers["\(rulesPath)/prompt-1"] = (Data("{}".utf8), 200)

        await parent.updateCommunityAgentPrompt(promptId: "prompt-1", prompt: "Rewritten rule")

        let request = try XCTUnwrap(CannedFeedURLProtocol.capturedRequests.first {
            $0.method == "PATCH" && $0.url.path == "\(rulesPath)/prompt-1"
        })
        let body = try XCTUnwrap(request.body?.data(using: .utf8))
        XCTAssertEqual(
            try JSONSerialization.jsonObject(with: body) as? [String: String],
            ["automod_action": "unpublish"]
        )
        XCTAssertNil(parent.agentPromptWorkspace.editedAction)
    }

    func testActionPickedWhileAnUpdateIsPendingSurvivesIt() async throws {
        let parent = try await loadRules(action: "record_only", canEditText: false)
        parent.agentPromptWorkspace.editedAction = .unpublish
        let path = "\(rulesPath)/prompt-1"
        CannedFeedURLProtocol.handlers[path] = (Data("{}".utf8), 200)
        CannedFeedURLProtocol.suspendResponse(path: path)

        let update = Task { await parent.updateCommunityAgentPrompt(promptId: "prompt-1", prompt: "") }
        let suspended = await CannedFeedURLProtocol.waitForSuspendedResponse(path: path)
        XCTAssertTrue(suspended)
        parent.agentPromptWorkspace.editedAction = .reviewQueue
        CannedFeedURLProtocol.releaseResponse(path: path)
        await update.value

        XCTAssertEqual(parent.agentPromptWorkspace.editedAction, .reviewQueue)
    }

    func testSaveDoesNotOverwriteRulesReloadedWhileItWasPending() async throws {
        let parent = try await loadRules(action: "record_only", canEditText: false)
        parent.agentPromptWorkspace.editedAction = .unpublish
        let path = "\(rulesPath)/prompt-1"
        CannedFeedURLProtocol.handlers[path] = (Data("{}".utf8), 200)
        CannedFeedURLProtocol.suspendResponse(path: path)

        let update = Task { await parent.updateCommunityAgentPrompt(promptId: "prompt-1", prompt: "") }
        let suspended = await CannedFeedURLProtocol.waitForSuspendedResponse(path: path)
        XCTAssertTrue(suspended)
        try serveRules(action: "review_queue", canEditText: false)
        await parent.agentPromptWorkspace.reload()
        CannedFeedURLProtocol.releaseResponse(path: path)
        await update.value

        XCTAssertEqual(parent.agentPromptWorkspace.selectedPrompt?.automodAction, .reviewQueue)
        XCTAssertNil(parent.agentPromptWorkspace.editedAction)
    }

    func testSavedActionStaysShownWhenReloadsDuringAndAfterTheSaveFail() async throws {
        let parent = try await loadRules(action: "record_only", canEditText: false)
        parent.agentPromptWorkspace.editedAction = .unpublish
        let path = "\(rulesPath)/prompt-1"
        CannedFeedURLProtocol.handlers[path] = (Data("{}".utf8), 200)
        CannedFeedURLProtocol.suspendResponse(path: path)

        let update = Task { await parent.updateCommunityAgentPrompt(promptId: "prompt-1", prompt: "") }
        let suspended = await CannedFeedURLProtocol.waitForSuspendedResponse(path: path)
        XCTAssertTrue(suspended)
        CannedFeedURLProtocol.handlers[rulesPath] = (Data("{}".utf8), 500)
        await parent.agentPromptWorkspace.reload()
        CannedFeedURLProtocol.releaseResponse(path: path)
        await update.value

        XCTAssertNotNil(parent.agentPromptWorkspace.refreshError)
        XCTAssertEqual(parent.agentPromptWorkspace.selectedPrompt?.automodAction, .unpublish)
        XCTAssertNil(parent.agentPromptWorkspace.editedAction)
    }

    func testSavedActionStaysOnTheRuleAndIsNotResentWhenTheRefreshFails() async throws {
        let parent = try await loadRules(action: "record_only", canEditText: true)
        parent.agentPromptWorkspace.editedAction = .unpublish
        CannedFeedURLProtocol.handlers["\(rulesPath)/prompt-1"] = (Data("{}".utf8), 200)
        CannedFeedURLProtocol.handlers[rulesPath] = (Data("{}".utf8), 500)

        await parent.updateCommunityAgentPrompt(promptId: "prompt-1", prompt: "")

        XCTAssertNotNil(parent.agentPromptWorkspace.refreshError)
        XCTAssertNil(parent.agentPromptWorkspace.editedAction)
        XCTAssertEqual(parent.agentPromptWorkspace.selectedPrompt?.automodAction, .unpublish)

        try serveRules(action: "review_queue", canEditText: true)
        await parent.agentPromptWorkspace.reload()

        XCTAssertEqual(parent.agentPromptWorkspace.selectedPrompt?.automodAction, .reviewQueue)
        let edit = try XCTUnwrap(parent.agentPromptEdit("prompt-1", text: "New text"))
        XCTAssertNil(edit.automodAction)
        XCTAssertEqual(edit.prompt, "New text")
    }

    func testUnknownRuleActionIsListedByItsRawValueAndNotSentBack() async throws {
        let parent = try await loadRules(action: "hold", canEditText: true)

        let list = CommunityAgentPromptList(viewModel: parent.agentPromptWorkspace)

        XCTAssertNoThrow(try list.inspect().find(text: "hold"))
        XCTAssertNil(parent.agentPromptEdit("prompt-1", text: "New text")?.automodAction)
    }

    func testRecentActionRowNamesItsRuleActionAndOmitsANullOne() async throws {
        let path = "/api/v1/communities/builders/automod/recent-actions"
        let cases: [(action: Any, namesAction: Bool)] = [("unpublish", true), (NSNull(), false)]
        for testCase in cases {
            var page = try XCTUnwrap(JSONSerialization.jsonObject(
                with: ApiFixtureLoader.data("web.communities.automod-recent-actions.default")
            ) as? [String: Any])
            var actions = try XCTUnwrap(page["automod_actions"] as? [[String: Any]])
            actions[0]["automod_action"] = testCase.action
            page["automod_actions"] = actions
            CannedFeedURLProtocol.handlers[path] = try (JSONSerialization.data(withJSONObject: page), 200)
            let viewModel = try CommunityDetailViewModel(client: makeClient(), slug: "builders")

            await viewModel.loadCommunityAutomodRecentActions()

            let detail = try XCTUnwrap(viewModel.summary.rows.first).detail
            XCTAssertEqual(detail.contains("Unpublish"), testCase.namesAction)
        }
    }

    private func serveRules(action: String, canEditText: Bool) throws {
        var page = try XCTUnwrap(JSONSerialization.jsonObject(
            with: ApiFixtureLoader.data("web.communities.agent-prompts.default")
        ) as? [String: Any])
        var rules = try XCTUnwrap(page["community_agent_prompts"] as? [[String: Any]])
        rules[0]["automod_action"] = action
        rules[0]["can_edit_text"] = canEditText
        page["community_agent_prompts"] = rules
        CannedFeedURLProtocol.handlers[rulesPath] = try (JSONSerialization.data(withJSONObject: page), 200)
    }

    private func loadRules(action: String, canEditText: Bool) async throws -> CommunityDetailViewModel {
        try serveRules(action: action, canEditText: canEditText)
        let parent = try CommunityDetailViewModel(
            client: makeClient(), slug: "builders", initialTab: .moderation,
            currentUserId: "user-1", isAdministrator: true
        )
        await parent.agentPromptWorkspace.reload()
        parent.agentPromptWorkspace.selectPrompt("prompt-1")
        return parent
    }
}
