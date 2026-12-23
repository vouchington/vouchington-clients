import Foundation
@testable import VouchaFeatures
import VouchaModels
import XCTest

/// What the selected rule's text field shows around a save that is running or has just finished.
@MainActor
final class CommunityRuleSaveTests: NativeRouteSurfaceViewModelTestCase {
    private let rulesPath = "/api/v1/communities/builders/agent-prompts"
    private var rulePath: String {
        "\(rulesPath)/prompt-1"
    }

    func testSavingAnActionWithABlankTextBoxShowsTheRuleTextAgain() async throws {
        let parent = try await loadRules()
        let stored = parent.agentPromptWorkspace.shownPrompt
        parent.agentPromptWorkspace.typePrompt(" \n ", for: "prompt-1")
        parent.agentPromptWorkspace.editedAction = .unpublish
        CannedFeedURLProtocol.handlers[rulePath] = (Data("{}".utf8), 200)
        CannedFeedURLProtocol.handlers[rulesPath] = (Data("{}".utf8), 500)

        await parent.updateCommunityAgentPrompt(promptId: "prompt-1")

        let body = try XCTUnwrap(CannedFeedURLProtocol.capturedRequests.last { $0.method == "PATCH" }?.body)
        XCTAssertEqual(
            try JSONSerialization.jsonObject(with: Data(body.utf8)) as? [String: String],
            ["automod_action": "unpublish"]
        )
        XCTAssertNil(parent.agentPromptWorkspace.editedPrompt)
        XCTAssertEqual(parent.agentPromptWorkspace.shownPrompt, stored)
    }

    func testTextRestoredDuringASaveOutlastsSomeoneElsesChange() async throws {
        for status in [200, 500] {
            let parent = try await loadRules()
            let original = parent.agentPromptWorkspace.shownPrompt
            parent.agentPromptWorkspace.typePrompt("Rewritten rule", for: "prompt-1")
            let update = try await startUpdate(parent, status: status)
            parent.agentPromptWorkspace.typePrompt(original, for: "prompt-1")
            try serveRules(prompt: "Changed elsewhere")
            await parent.agentPromptWorkspace.reload()

            CannedFeedURLProtocol.releaseResponse(path: rulePath)
            await update.value

            XCTAssertEqual(parent.agentPromptWorkspace.editedPrompt, original, "status \(status)")
        }
    }

    func testARunningSaveIsStillTrackedAfterChoosingAnotherRuleAndBack() async throws {
        let parent = try await loadRules()
        let original = parent.agentPromptWorkspace.shownPrompt
        parent.agentPromptWorkspace.typePrompt("Rewritten rule", for: "prompt-1")
        let update = try await startUpdate(parent, status: 200)
        parent.agentPromptWorkspace.selectPrompt("prompt-2")
        parent.agentPromptWorkspace.selectPrompt("prompt-1")
        parent.agentPromptWorkspace.typePrompt("Half typed", for: "prompt-1")
        parent.agentPromptWorkspace.typePrompt(original, for: "prompt-1")
        try serveRules(prompt: "Rewritten rule")
        await parent.agentPromptWorkspace.reload()

        CannedFeedURLProtocol.releaseResponse(path: rulePath)
        await update.value

        XCTAssertEqual(parent.agentPromptWorkspace.editedPrompt, original)
    }

    func testASaveFinishingAfterTheRulesWereReopenedKeepsTheNewerRows() async throws {
        let parent = try await loadRules()
        parent.agentPromptWorkspace.typePrompt("Rewritten rule", for: "prompt-1")
        let update = try await startUpdate(parent, status: 200)
        parent.agentPromptWorkspace.close()
        try serveRules(prompt: "Changed elsewhere")
        await parent.agentPromptWorkspace.reload()
        CannedFeedURLProtocol.handlers[rulesPath] = (Data("{}".utf8), 500)

        CannedFeedURLProtocol.releaseResponse(path: rulePath)
        await update.value

        XCTAssertEqual(parent.agentPromptWorkspace.selectedPrompt?.prompt, "Changed elsewhere")
        XCTAssertEqual(parent.agentPromptWorkspace.shownPrompt, "Changed elsewhere")
    }

    func testRulesReopenedBeforeASaveFinishedAreReadAgain() async throws {
        let parent = try await loadRules()
        parent.agentPromptWorkspace.typePrompt("Rewritten rule", for: "prompt-1")
        let update = try await startUpdate(parent, status: 200)
        parent.agentPromptWorkspace.close()
        await parent.agentPromptWorkspace.reload()
        try serveRules(prompt: "Rewritten rule")

        CannedFeedURLProtocol.releaseResponse(path: rulePath)
        await update.value

        XCTAssertEqual(parent.agentPromptWorkspace.shownPrompt, "Rewritten rule")
    }

    private func startUpdate(_ parent: CommunityDetailViewModel, status: Int) async throws -> Task<Void, Never> {
        CannedFeedURLProtocol.handlers[rulePath] = (Data("{}".utf8), status)
        CannedFeedURLProtocol.suspendResponse(path: rulePath)
        let update = Task { await parent.updateCommunityAgentPrompt(promptId: "prompt-1") }
        let suspended = await CannedFeedURLProtocol.waitForSuspendedResponse(path: rulePath)
        XCTAssertTrue(suspended)
        return update
    }

    /// Serves `prompt-1` and a second rule, `prompt-2`.
    private func serveRules(prompt: String? = nil) throws {
        var page = try XCTUnwrap(JSONSerialization.jsonObject(
            with: ApiFixtureLoader.data("web.communities.agent-prompts.default")
        ) as? [String: Any])
        var first = try XCTUnwrap((page["community_agent_prompts"] as? [[String: Any]])?.first)
        first["can_edit_text"] = true
        first["automod_action"] = "record_only"
        if let prompt { first["prompt"] = prompt }
        var second = first
        second["id"] = "prompt-2"
        page["community_agent_prompts"] = [first, second]
        CannedFeedURLProtocol.handlers[rulesPath] = try (JSONSerialization.data(withJSONObject: page), 200)
    }

    private func loadRules() async throws -> CommunityDetailViewModel {
        try serveRules()
        let parent = try CommunityDetailViewModel(
            client: makeClient(), slug: "builders", initialTab: .moderation,
            currentUserId: "user-1", isAdministrator: true
        )
        await parent.agentPromptWorkspace.reload()
        parent.agentPromptWorkspace.selectPrompt("prompt-1")
        return parent
    }
}
