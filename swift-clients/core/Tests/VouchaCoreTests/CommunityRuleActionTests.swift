import Foundation
import VouchaAPI
import VouchaModels
import XCTest

final class CommunityRuleActionTests: XCTestCase {
    func testCommunityWithoutAutomodActionDecodesAndRoundTrips() throws {
        let data = ApiFixtureLoader.data("web.communities.show.default")
        XCTAssertFalse(String(bytes: data, encoding: .utf8)?.contains("automod_action") ?? true)

        let response = try makeVouchaDecoder().decode(CommunityResponse.self, from: data)
        let encoded = try JSONEncoder().encode(response.community)

        XCTAssertFalse(response.community.id.isEmpty)
        XCTAssertFalse(String(bytes: encoded, encoding: .utf8)?.contains("automod_action") ?? true)
    }

    func testRuleWithoutTextPermissionSendsOnlyTheChosenAction() throws {
        let rule = try rule(action: "record_only", canEditText: false)

        let edit = try XCTUnwrap(rule.edit(text: "Rewritten rule", action: .unpublish))
        let endpoint = Endpoint.updateCommunityAgentPrompt(idOrSlug: "builders", promptId: rule.id, edit: edit)

        XCTAssertEqual(try json(endpoint), ["automod_action": "unpublish"])
        XCTAssertNil(rule.edit(text: "Rewritten rule", action: nil))
        XCTAssertNil(rule.edit(text: "Rewritten rule", action: .recordOnly))
    }

    func testRuleWithTextPermissionSendsOnlyWhatChanged() throws {
        let rule = try rule(action: "record_only", canEditText: true)

        XCTAssertEqual(rule.edit(text: "  New text ", action: nil)?.prompt, "New text")
        XCTAssertNil(rule.edit(text: "New text", action: .recordOnly)?.automodAction)
        XCTAssertNil(rule.edit(text: rule.prompt, action: nil))
        XCTAssertNil(rule.edit(text: "  ", action: nil))
    }

    func testSavedEditChangesOnlyTheFieldsItSent() throws {
        let rule = try rule(action: "record_only", canEditText: true)

        let renamed = rule.applying(CommunityAgentPromptEdit(prompt: "New text"))
        let acted = rule.applying(CommunityAgentPromptEdit(automodAction: .unpublish))

        XCTAssertEqual(renamed.prompt, "New text")
        XCTAssertEqual(renamed.automodAction, .recordOnly)
        XCTAssertEqual(acted.prompt, rule.prompt)
        XCTAssertEqual(acted.automodAction, .unpublish)
    }

    func testRestoringAnUntidyRuleTextIsNotAChange() throws {
        let rule = try rule(action: "record_only", canEditText: true)
            .applying(CommunityAgentPromptEdit(prompt: "  First\r\nSecond  "))

        XCTAssertNil(rule.edit(text: rule.prompt, action: nil))
        XCTAssertNil(rule.edit(text: "First\nSecond", action: nil))
        XCTAssertNil(rule.edit(text: rule.prompt, action: .unpublish)?.prompt)
    }

    func testRecentActionWithNullActionDecodes() throws {
        let response = try makeVouchaDecoder().decode(
            CommunityAutomodRecentActionsResponse.self,
            from: ApiFixtureLoader.data("web.communities.automod-recent-actions.default")
        )

        let action = try XCTUnwrap(response.automodActions.first)
        XCTAssertNil(action.automodAction)
    }

    func testUnknownActionDecodesKeepsItsRawValueAndIsNeverSentBack() throws {
        let rule = try rule(action: "quarantine", canEditText: true)

        XCTAssertEqual(rule.automodAction.rawValue, "quarantine")
        XCTAssertFalse(rule.automodAction.isSelectable)
        XCTAssertNil(rule.edit(text: "New text", action: rule.automodAction)?.automodAction)
        XCTAssertNil(rule.edit(text: rule.prompt, action: CommunityAutomodActionSetting(rawValue: "escalate")))
        let create = Endpoint.createCommunityAgentPrompt(
            idOrSlug: "builders", prompt: "Be kind", automodAction: rule.automodAction
        )
        XCTAssertEqual(try json(create), ["prompt": "Be kind"])
    }

    func testChoosingHoldSendsHold() throws {
        let rule = try rule(action: "record_only", canEditText: false)

        let edit = try XCTUnwrap(rule.edit(text: rule.prompt, action: .hold))
        let endpoint = Endpoint.updateCommunityAgentPrompt(idOrSlug: "builders", promptId: rule.id, edit: edit)

        XCTAssertEqual(try json(endpoint), ["automod_action": "hold"])
        XCTAssertTrue(CommunityAutomodActionSetting.selectable.contains(.hold))
    }

    func testRuleChangesToAndFromApprove() throws {
        for (from, to) in [("record_only", "approve"), ("approve", "hold")] {
            let rule = try rule(action: from, canEditText: false)

            let edit = try XCTUnwrap(rule.edit(text: rule.prompt, action: .init(rawValue: to)))
            let endpoint = Endpoint.updateCommunityAgentPrompt(idOrSlug: "builders", promptId: rule.id, edit: edit)

            XCTAssertEqual(try json(endpoint), ["automod_action": to])
        }
    }

    func testNewRuleCanApprove() throws {
        let create = Endpoint.createCommunityAgentPrompt(
            idOrSlug: "builders", prompt: "Be kind", automodAction: .approve
        )

        XCTAssertEqual(try json(create), ["prompt": "Be kind", "automod_action": "approve"])
        XCTAssertEqual(CommunityAutomodActionSetting.selectable, [.recordOnly, .approve, .hold, .unpublish])
    }

    func testApprovedRecentActionDecodesItsStateActionAndRule() throws {
        var page = try XCTUnwrap(JSONSerialization.jsonObject(
            with: ApiFixtureLoader.data("web.communities.automod-recent-actions.default")
        ) as? [String: Any])
        var actions = try XCTUnwrap(page["automod_actions"] as? [[String: Any]])
        actions[0]["current_state"] = "approved"
        actions[0]["automod_action"] = "approve"
        actions[0]["rule_text"] = "Questions about budgeting are welcome"
        page["automod_actions"] = actions

        let response = try makeVouchaDecoder().decode(
            CommunityAutomodRecentActionsResponse.self,
            from: JSONSerialization.data(withJSONObject: page)
        )

        let action = try XCTUnwrap(response.automodActions.first)
        XCTAssertEqual(action.currentState, .approved)
        XCTAssertEqual(action.automodAction, .approve)
        XCTAssertEqual(action.ruleText, "Questions about budgeting are welcome")
    }

    func testOnlyHeldAndApprovedActionsTakeALabelOnly() {
        XCTAssertTrue(CommunityAutomodActionCurrentState.held.takesLabelOnly)
        XCTAssertTrue(CommunityAutomodActionCurrentState.approved.takesLabelOnly)
        let others: [CommunityAutomodActionCurrentState] = [
            .rejected, .inReview, .unpublished, .init(rawValue: "quarantined")
        ]
        for state in others {
            XCTAssertFalse(state.takesLabelOnly)
        }
    }

    func testRecentActionStateKeepsAnUnknownRawValue() throws {
        let decoder = makeVouchaDecoder()
        let states = try decoder.decode(
            [CommunityAutomodActionCurrentState].self, from: Data(#"["held","quarantined"]"#.utf8)
        )

        XCTAssertEqual(states, [.held, .init(rawValue: "quarantined")])
    }

    private func rule(action: String, canEditText: Bool) throws -> CommunityAgentPrompt {
        var page = try XCTUnwrap(JSONSerialization.jsonObject(
            with: ApiFixtureLoader.data("web.communities.agent-prompts.default")
        ) as? [String: Any])
        var rule = try XCTUnwrap((page["community_agent_prompts"] as? [[String: Any]])?.first)
        rule["automod_action"] = action
        rule["can_edit_text"] = canEditText
        page["community_agent_prompts"] = [rule]
        let response = try makeVouchaDecoder().decode(
            CommunityAgentPromptsResponse.self,
            from: JSONSerialization.data(withJSONObject: page)
        )
        return try XCTUnwrap(response.communityAgentPrompts.first)
    }

    private func json(_ endpoint: Endpoint) throws -> [String: String] {
        let encoder = JSONEncoder()
        if endpoint.bodyKeyEncodingStrategy == .convertToSnakeCase {
            encoder.keyEncodingStrategy = .convertToSnakeCase
        }
        let body = try XCTUnwrap(endpoint.body)
        let data = try encoder.encode(body)
        return try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: String])
    }
}
