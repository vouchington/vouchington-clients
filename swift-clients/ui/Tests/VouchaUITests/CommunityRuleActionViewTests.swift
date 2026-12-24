import Foundation
import SwiftUI
import ViewInspector
@testable import VouchaFeatures
import VouchaModels
import XCTest

@MainActor
final class CommunityRuleActionViewTests: NativeRouteSurfaceViewModelTestCase {
    private let rulesPath = "/api/v1/communities/builders/agent-prompts"

    func testRuleWithoutTextPermissionChangesOnlyItsAction() async throws {
        let parent = try await loadRules(action: "record_only", canEditText: false)
        parent.agentPromptWorkspace.draftPrompt = "Draft for a new rule"
        for text in ["Rewritten rule", ""] {
            parent.agentPromptWorkspace.typePrompt(text, for: "prompt-1")
            XCTAssertFalse(parent.canUpdateAgentPrompt("prompt-1"))
        }
        parent.agentPromptWorkspace.editedAction = .unpublish
        CannedFeedURLProtocol.handlers["\(rulesPath)/prompt-1"] = (Data("{}".utf8), 200)

        await parent.updateCommunityAgentPrompt(promptId: "prompt-1")

        let request = try XCTUnwrap(CannedFeedURLProtocol.capturedRequests.first {
            $0.method == "PATCH" && $0.url.path == "\(rulesPath)/prompt-1"
        })
        let body = try XCTUnwrap(request.body?.data(using: .utf8))
        XCTAssertEqual(
            try JSONSerialization.jsonObject(with: body) as? [String: String],
            ["automod_action": "unpublish"]
        )
        XCTAssertNil(parent.agentPromptWorkspace.editedAction)
        XCTAssertFalse(parent.agentPromptWorkspace.showsPromptRequired)
    }

    func testActionPickedWhileAnUpdateIsPendingSurvivesIt() async throws {
        let parent = try await loadRules(action: "record_only", canEditText: false)
        parent.agentPromptWorkspace.editedAction = .unpublish
        let path = "\(rulesPath)/prompt-1"
        CannedFeedURLProtocol.handlers[path] = (Data("{}".utf8), 200)
        CannedFeedURLProtocol.suspendResponse(path: path)

        let update = Task { await parent.updateCommunityAgentPrompt(promptId: "prompt-1") }
        let suspended = await CannedFeedURLProtocol.waitForSuspendedResponse(path: path)
        XCTAssertTrue(suspended)
        parent.agentPromptWorkspace.editedAction = .hold
        CannedFeedURLProtocol.releaseResponse(path: path)
        await update.value

        XCTAssertEqual(parent.agentPromptWorkspace.editedAction, .hold)
    }

    func testSaveDoesNotOverwriteRulesReloadedWhileItWasPending() async throws {
        let parent = try await loadRules(action: "record_only", canEditText: false)
        parent.agentPromptWorkspace.editedAction = .unpublish
        let path = "\(rulesPath)/prompt-1"
        CannedFeedURLProtocol.handlers[path] = (Data("{}".utf8), 200)
        CannedFeedURLProtocol.suspendResponse(path: path)

        let update = Task { await parent.updateCommunityAgentPrompt(promptId: "prompt-1") }
        let suspended = await CannedFeedURLProtocol.waitForSuspendedResponse(path: path)
        XCTAssertTrue(suspended)
        try serveRules(action: "hold", canEditText: false)
        await parent.agentPromptWorkspace.reload()
        CannedFeedURLProtocol.releaseResponse(path: path)
        await update.value

        XCTAssertEqual(parent.agentPromptWorkspace.selectedPrompt?.automodAction, .hold)
        XCTAssertNil(parent.agentPromptWorkspace.editedAction)
    }

    func testSavedActionStaysShownWhenReloadsDuringAndAfterTheSaveFail() async throws {
        let parent = try await loadRules(action: "record_only", canEditText: false)
        parent.agentPromptWorkspace.editedAction = .unpublish
        let path = "\(rulesPath)/prompt-1"
        CannedFeedURLProtocol.handlers[path] = (Data("{}".utf8), 200)
        CannedFeedURLProtocol.suspendResponse(path: path)

        let update = Task { await parent.updateCommunityAgentPrompt(promptId: "prompt-1") }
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

        await parent.updateCommunityAgentPrompt(promptId: "prompt-1")

        XCTAssertNotNil(parent.agentPromptWorkspace.refreshError)
        XCTAssertNil(parent.agentPromptWorkspace.editedAction)
        XCTAssertEqual(parent.agentPromptWorkspace.selectedPrompt?.automodAction, .unpublish)

        try serveRules(action: "hold", canEditText: true)
        await parent.agentPromptWorkspace.reload()

        XCTAssertEqual(parent.agentPromptWorkspace.selectedPrompt?.automodAction, .hold)
        parent.agentPromptWorkspace.typePrompt("New text", for: "prompt-1")
        let edit = try XCTUnwrap(parent.agentPromptEdit("prompt-1"))
        XCTAssertNil(edit.automodAction)
        XCTAssertEqual(edit.prompt, "New text")
    }

    func testChangingOnlyTheActionWithANewRuleDraftSendsNoText() async throws {
        let parent = try await loadRules(action: "record_only", canEditText: true)
        parent.agentPromptWorkspace.draftPrompt = "Draft for a new rule"
        parent.agentPromptWorkspace.editedAction = .unpublish

        let body = try await updateBody(parent)

        XCTAssertEqual(body, ["automod_action": "unpublish"])
        XCTAssertEqual(parent.agentPromptWorkspace.draftPrompt, "Draft for a new rule")
    }

    func testRuleTextFieldShowsTheRuleAndSendsOnlyWhatWasTyped() async throws {
        let parent = try await loadRules(action: "record_only", canEditText: true)
        parent.agentPromptWorkspace.draftPrompt = "Draft for a new rule"
        let controls = CommunityAgentAndAutomodControls(viewModel: parent, isSignedIn: true, showSignIn: {})
        let loaded = try XCTUnwrap(parent.agentPromptWorkspace.selectedPrompt?.prompt)
        let field = try ruleTextField(controls)
        XCTAssertEqual(try field.input(), loaded)
        try field.setInput(loaded)
        XCTAssertNil(parent.agentPromptWorkspace.editedPrompt)
        XCTAssertTrue(try controls.inspect().find(button: "Update").isDisabled())
        try field.setInput("Rewritten rule")

        let body = try await updateBody(parent)

        XCTAssertEqual(body, ["prompt": "Rewritten rule"])
        XCTAssertNil(parent.agentPromptWorkspace.editedPrompt)
    }

    func testRestoringAnUntidyRuleTextSendsOnlyTheAction() async throws {
        let parent = try await loadRules(action: "record_only", canEditText: true)
        try serveRules(action: "record_only", canEditText: true, prompt: "  First\r\nSecond  ")
        await parent.agentPromptWorkspace.reload()
        let controls = CommunityAgentAndAutomodControls(viewModel: parent, isSignedIn: true, showSignIn: {})
        let shown = parent.agentPromptWorkspace.shownPrompt
        parent.agentPromptWorkspace.typePrompt("Something else", for: "prompt-1")
        parent.agentPromptWorkspace.typePrompt(shown, for: "prompt-1")
        XCTAssertTrue(try controls.inspect().find(button: "Update").isDisabled())
        parent.agentPromptWorkspace.editedAction = .unpublish

        let body = try await updateBody(parent)

        XCTAssertEqual(body, ["automod_action": "unpublish"])
    }

    func testRuleWithoutTextPermissionHasNoTextField() async throws {
        let parent = try await loadRules(action: "record_only", canEditText: false)
        let controls = CommunityAgentAndAutomodControls(viewModel: parent, isSignedIn: true, showSignIn: {})

        XCTAssertThrowsError(try ruleTextField(controls))
    }

    func testSavedTextStaysShownWhenTheRefreshFails() async throws {
        let parent = try await loadRules(action: "record_only", canEditText: true)
        parent.agentPromptWorkspace.typePrompt("Rewritten rule", for: "prompt-1")
        CannedFeedURLProtocol.handlers[rulesPath] = (Data("{}".utf8), 500)

        _ = try await updateBody(parent)

        XCTAssertNil(parent.agentPromptWorkspace.editedPrompt)
        XCTAssertEqual(parent.agentPromptWorkspace.shownPrompt, "Rewritten rule")
    }

    func testTextTypedWhileASaveIsPendingSurvivesIt() async throws {
        let parent = try await loadRules(action: "record_only", canEditText: true)
        let original = parent.agentPromptWorkspace.shownPrompt
        let path = "\(rulesPath)/prompt-1"
        CannedFeedURLProtocol.handlers[path] = (Data("{}".utf8), 200)
        for newer in ["Newer text", original] {
            try serveRules(action: "record_only", canEditText: true)
            await parent.agentPromptWorkspace.reload()
            parent.agentPromptWorkspace.typePrompt("Rewritten rule", for: "prompt-1")
            CannedFeedURLProtocol.suspendResponse(path: path)
            let update = Task { await parent.updateCommunityAgentPrompt(promptId: "prompt-1") }
            let suspended = await CannedFeedURLProtocol.waitForSuspendedResponse(path: path)
            XCTAssertTrue(suspended)
            parent.agentPromptWorkspace.typePrompt(newer, for: "prompt-1")
            try serveRules(action: "record_only", canEditText: true, prompt: "Rewritten rule")
            await parent.agentPromptWorkspace.reload()
            CannedFeedURLProtocol.releaseResponse(path: path)
            await update.value

            XCTAssertEqual(parent.agentPromptWorkspace.editedPrompt, newer)
        }
    }

    func testReloadUpdatesTheShownTextAndNeverResendsAnUndoneEdit() async throws {
        let parent = try await loadRules(action: "record_only", canEditText: true)
        let original = parent.agentPromptWorkspace.shownPrompt
        parent.agentPromptWorkspace.typePrompt("Half typed", for: "prompt-1")
        parent.agentPromptWorkspace.typePrompt(original, for: "prompt-1")

        try serveRules(action: "record_only", canEditText: true, prompt: "Changed elsewhere")
        await parent.agentPromptWorkspace.reload()

        XCTAssertEqual(parent.agentPromptWorkspace.shownPrompt, "Changed elsewhere")
        XCTAssertNil(parent.agentPromptEdit("prompt-1"))
    }

    func testTextFromAFailedSaveIsNotSentBackAfterSomeoneElseSavesIt() async throws {
        let parent = try await loadRules(action: "record_only", canEditText: true)
        let original = parent.agentPromptWorkspace.shownPrompt
        parent.agentPromptWorkspace.typePrompt("Rewritten rule", for: "prompt-1")
        CannedFeedURLProtocol.handlers["\(rulesPath)/prompt-1"] = (Data("{}".utf8), 500)
        await parent.updateCommunityAgentPrompt(promptId: "prompt-1")
        parent.agentPromptWorkspace.typePrompt(original, for: "prompt-1")

        try serveRules(action: "record_only", canEditText: true, prompt: "Rewritten rule")
        await parent.agentPromptWorkspace.reload()

        XCTAssertNil(parent.agentPromptWorkspace.editedPrompt)
    }

    func testPendingTextEditSurvivesAReloadAndIsDroppedWithItsRule() async throws {
        let parent = try await loadRules(action: "record_only", canEditText: true)
        parent.agentPromptWorkspace.typePrompt("My edit", for: "prompt-1")

        try serveRules(action: "record_only", canEditText: true, prompt: "Changed elsewhere")
        await parent.agentPromptWorkspace.reload()
        XCTAssertEqual(parent.agentPromptWorkspace.shownPrompt, "My edit")

        try serveRules(action: "record_only", canEditText: true, id: "prompt-2")
        await parent.agentPromptWorkspace.reload()
        XCTAssertNil(parent.agentPromptWorkspace.editedPrompt)
    }

    func testRuleChangesToAndFromApprove() async throws {
        for (from, to) in [("record_only", "approve"), ("approve", "unpublish")] {
            let parent = try await loadRules(action: from, canEditText: true)
            parent.agentPromptWorkspace.editedAction = .init(rawValue: to)

            let body = try await updateBody(parent)

            XCTAssertEqual(body, ["automod_action": to])
        }
    }

    func testApprovingRuleIsNamedAndDescribed() async throws {
        let parent = try await loadRules(action: "approve", canEditText: true)

        let list = CommunityAgentPromptList(viewModel: parent.agentPromptWorkspace)
        let picker = CommunityRuleActionPicker(action: .constant(.approve), identifier: "rule-action")

        XCTAssertNoThrow(try list.inspect().find(text: "Approve"))
        XCTAssertNoThrow(try picker.inspect().find(
            text: "Approve a post that is waiting for approval. It has no effect on a published post. " +
                "Write the rule as a description of the posts to approve."
        ))
    }

    func testUnknownRuleActionIsListedByItsRawValueAndNotSentBack() async throws {
        let parent = try await loadRules(action: "quarantine", canEditText: true)

        let list = CommunityAgentPromptList(viewModel: parent.agentPromptWorkspace)

        XCTAssertNoThrow(try list.inspect().find(text: "quarantine"))
        parent.agentPromptWorkspace.typePrompt("New text", for: "prompt-1")
        XCTAssertNil(parent.agentPromptEdit("prompt-1")?.automodAction)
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

    private func ruleTextField(
        _ controls: CommunityAgentAndAutomodControls
    ) throws -> InspectableView<ViewType.TextField> {
        try controls.inspect().find(ViewType.TextField.self) {
            try $0.accessibilityIdentifier() == "community-agent-prompt-text"
        }
    }

    private func updateBody(_ parent: CommunityDetailViewModel) async throws -> [String: String] {
        let path = "\(rulesPath)/prompt-1"
        CannedFeedURLProtocol.handlers[path] = (Data("{}".utf8), 200)
        await parent.updateCommunityAgentPrompt(promptId: "prompt-1")
        let request = try XCTUnwrap(CannedFeedURLProtocol.capturedRequests.last {
            $0.method == "PATCH" && $0.url.path == path
        })
        let body = try XCTUnwrap(request.body?.data(using: .utf8))
        return try XCTUnwrap(JSONSerialization.jsonObject(with: body) as? [String: String])
    }

    private func serveRules(
        action: String, canEditText: Bool, prompt: String? = nil, id: String? = nil
    ) throws {
        var page = try XCTUnwrap(JSONSerialization.jsonObject(
            with: ApiFixtureLoader.data("web.communities.agent-prompts.default")
        ) as? [String: Any])
        var rules = try XCTUnwrap(page["community_agent_prompts"] as? [[String: Any]])
        rules[0]["automod_action"] = action
        rules[0]["can_edit_text"] = canEditText
        if let prompt { rules[0]["prompt"] = prompt }
        if let id { rules[0]["id"] = id }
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
