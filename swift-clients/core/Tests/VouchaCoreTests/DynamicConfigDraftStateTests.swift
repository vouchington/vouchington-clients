import Foundation
@testable import VouchaAPI
import XCTest

final class DynamicConfigDraftStateTests: XCTestCase {
    func testConflictKeepsTheDraftAndComparesAgainstTheShownValue() throws {
        let namespace = try makeNamespace(enabled: false, mode: "off", note: "a")
        var state = DynamicConfigDraftState()
        state.load(namespace, isRefresh: false)
        state.drafts["mode"] = "observe"

        state.recordConflict(field: "mode", .init(requested: .string("observe"), current: .string("enforce")))

        XCTAssertEqual(state.drafts["mode"], "observe")
        XCTAssertEqual(state.expected(for: namespace.fields[1]), .string("enforce"))
    }

    func testRefreshReplacesTheShownValueEvenWhenItIsTheOneFirstLoaded() throws {
        let namespace = try makeNamespace(enabled: false, mode: "off", note: "a")
        var state = DynamicConfigDraftState()
        state.load(namespace, isRefresh: false)
        state.drafts["mode"] = "observe"
        state.drafts["note"] = "unsaved"
        state.recordConflict(field: "mode", .init(requested: .string("observe"), current: .string("enforce")))

        state.load(namespace, isRefresh: true)

        XCTAssertEqual(state.conflicts["mode"]?.current, .string("off"))
        XCTAssertEqual(state.expected(for: namespace.fields[1]), .string("off"))
        XCTAssertEqual(state.drafts["mode"], "observe")
        XCTAssertEqual(state.drafts["note"], "a")
    }

    func testConflictKeepsTheRelatedSettingsUntilARefresh() throws {
        let namespace = try makeNamespace(enabled: false, mode: "off", note: "a")
        let related = [DynamicConfigSetting(name: "note", value: .string("b"))]
        var state = DynamicConfigDraftState()
        state.load(namespace, isRefresh: false)
        state.recordConflict(
            field: "mode",
            .init(requested: .string("observe"), current: .string("off"), related: related)
        )

        XCTAssertEqual(state.conflicts["mode"]?.related, related)
        XCTAssertEqual(state.expected(for: namespace.fields[1]), .string("off"))

        state.load(namespace, isRefresh: true)

        XCTAssertEqual(state.conflicts["mode"]?.related, [])
    }

    func testLoadingAnotherNamespaceDropsConflicts() throws {
        let namespace = try makeNamespace(enabled: false, mode: "off", note: "a")
        var state = DynamicConfigDraftState()
        state.load(namespace, isRefresh: false)
        state.drafts["mode"] = "observe"
        state.recordConflict(field: "mode", .init(requested: .string("observe"), current: .string("enforce")))

        state.load(namespace, isRefresh: false)

        XCTAssertTrue(state.conflicts.isEmpty)
        XCTAssertEqual(state.drafts["mode"], "off")
    }

    func testSaveOfAnotherFieldKeepsTheStartingValueOnlyForEditedDrafts() throws {
        var state = DynamicConfigDraftState()
        try state.load(makeNamespace(enabled: false, mode: "off", note: "a"), isRefresh: false)
        state.drafts["mode"] = "observe"
        let saved = try makeNamespace(enabled: true, mode: "enforce", note: "b")

        state.applySaved(saved, field: "enabled")

        XCTAssertEqual(state.drafts["mode"], "observe")
        XCTAssertEqual(state.expected(for: saved.fields[1]), .string("off"))
        XCTAssertEqual(state.drafts["note"], "b")
        XCTAssertEqual(state.expected(for: saved.fields[2]), .string("b"))
        XCTAssertEqual(state.expected(for: saved.fields[0]), .boolean(true))
    }

    func testSaveOfAnotherFieldKeepsAConflictedDraftThatMatchesItsStartingValue() throws {
        var state = DynamicConfigDraftState()
        try state.load(makeNamespace(enabled: false, mode: "off", note: "a"), isRefresh: false)
        state.recordConflict(field: "mode", .init(requested: .string("observe"), current: .string("enforce")))
        state.drafts["mode"] = "off"
        let saved = try makeNamespace(enabled: true, mode: "enforce", note: "a")

        state.applySaved(saved, field: "enabled")

        XCTAssertEqual(state.drafts["mode"], "off")
        XCTAssertEqual(state.expected(for: saved.fields[1]), .string("enforce"))
    }

    func testSaveOfAnotherFieldDropsAStaleBooleanDraft() throws {
        var state = DynamicConfigDraftState()
        try state.load(makeNamespace(enabled: false, mode: "off", note: "a"), isRefresh: false)
        state.drafts["enabled"] = "stale-boolean"

        try state.applySaved(makeNamespace(enabled: false, mode: "observe", note: "a"), field: "mode")

        XCTAssertNil(state.drafts["enabled"])
    }

    func testSavingAConflictedFieldClearsItsConflictAndReseedsIt() throws {
        var state = DynamicConfigDraftState()
        try state.load(makeNamespace(enabled: false, mode: "off", note: "a"), isRefresh: false)
        state.drafts["mode"] = "observe"
        state.recordConflict(field: "mode", .init(requested: .string("observe"), current: .string("enforce")))
        let saved = try makeNamespace(enabled: false, mode: "observe", note: "a")

        state.applySaved(saved, field: "mode")

        XCTAssertNil(state.conflicts["mode"])
        XCTAssertEqual(state.drafts["mode"], "observe")
        XCTAssertEqual(state.expected(for: saved.fields[1]), .string("observe"))
    }

    func testReplacingAnAppliedValueUpdatesTheFieldAndConfigOnly() throws {
        let namespace = try makeNamespace(enabled: false, mode: "off", note: "a")

        let applied = namespace.replacingValue(.boolean(true), of: "enabled")

        XCTAssertEqual(applied.fields.map(\.value), [.boolean(true), .string("off"), .string("a")])
        XCTAssertEqual(applied.config["enabled"], .boolean(true))
        XCTAssertEqual(applied.config["mode"], .string("off"))
    }

    func testOnlyTheExactStatusAndCodeMapToTheNewOutcomes() async throws {
        let conflict = "DYNAMIC_CONFIG_CONFLICT"
        let saved = "DYNAMIC_CONFIG_SAVED_WITHOUT_HISTORY"
        let refused = try await failure(status: 409, code: conflict)
        XCTAssertEqual(
            refused as? DynamicConfigConflictFailure,
            DynamicConfigConflictFailure(current: [.init(name: "apiAccess", value: .boolean(true))])
        )
        let applied = try await failure(status: 500, code: saved)
        XCTAssertTrue(DynamicConfigSaveFailure.isSavedWithoutHistory(applied))

        for (status, code) in [(409, "SOMETHING_ELSE"), (500, conflict), (409, saved), (503, saved)] {
            let other = try await failure(status: status, code: code)
            XCTAssertNil(other as? DynamicConfigConflictFailure, "\(status) \(code)")
            XCTAssertFalse(DynamicConfigSaveFailure.isSavedWithoutHistory(other), "\(status) \(code)")
        }
    }

    private func failure(status: Int, code: String) async throws -> any Error {
        let url = try XCTUnwrap(URL(string: "https://example.test"))
        let response = try XCTUnwrap(HTTPURLResponse(url: url, statusCode: status, httpVersion: nil, headerFields: nil))
        let data = Data(#"{"code":"\#(code)","current":{"apiAccess":true}}"#.utf8)
        do {
            try await APIClient(config: .init(baseURL: url), bootstrapSession: false)
                .validate(response: response, data: data)
        } catch {
            return error
        }
        return try XCTUnwrap(nil as (any Error)?, "status \(status) did not throw")
    }

    private func makeNamespace(enabled: Bool, mode: String, note: String) throws -> DynamicConfigNamespace {
        let json = """
        {"namespace":"text","label":"Text","description":"Text","fieldCount":3,"canView":true,"canUpdate":true,
        "config":{"enabled":\(enabled),"mode":"\(mode)","note":"\(note)"},"fields":[
        {"name":"enabled","type":"boolean","description":"Enabled","value":\(enabled)},
        {"name":"mode","type":"string","description":"Mode","value":"\(mode)"},
        {"name":"note","type":"string","description":"Note","value":"\(note)"}]}
        """
        return try JSONDecoder().decode(DynamicConfigNamespace.self, from: Data(json.utf8))
    }
}
