import Foundation
import ViewInspector
@testable import VouchaAPI
@testable import VouchaFeatures
import VouchaLocalization
import XCTest

@MainActor
final class DynamicConfigRelatedConflictTests: XCTestCase {
    private static let path = "/api/v1/dynamic-config/namespaces/vote-weight-config"
    private static let otherPath = "/api/v1/dynamic-config/namespaces/text"
    private static let saved = "threshold_30_days_ms"
    private static let fixture = "native.dynamic-config.update.conflict-related-settings"

    override func setUp() {
        super.setUp()
        CannedFeedURLProtocol.discardPendingResponses()
        CannedFeedURLProtocol.handlers = [:]
        CannedFeedURLProtocol.queuedHandlers = [:]
        CannedFeedURLProtocol.capturedURLs = []
        CannedFeedURLProtocol.capturedMethods = []
        CannedFeedURLProtocol.capturedBodies = []
        for path in [Self.path, Self.otherPath] {
            CannedFeedURLProtocol.handlers[path + "/history"] = (Data(#"{"history":[]}"#.utf8), 200)
        }
    }

    func testFixtureShowsAllEighteenSettingsAndRetriesOnlyTheSavedField() async throws {
        let conflict = (ApiFixtureLoader.data(Self.fixture), 409, TimeInterval(0))
        CannedFeedURLProtocol.queuedHandlers[Self.path] = try [(voteWeights(), 200, 0), conflict, conflict]
        let viewModel = makeViewModel()
        await viewModel.select("vote-weight-config")
        viewModel.drafts[Self.saved] = "1296000000"

        try await viewModel.saveDraft(field: savedField(viewModel))

        let message = sentence(
            "3456000000, multiplier_2_plus_oauth: 2, multiplier_account_1_year: 2, " +
                "multiplier_account_2_years: 2, multiplier_account_30_days: 2, multiplier_account_5_years: 2, " +
                "multiplier_admin: 10000, multiplier_has_oauth: 1.5, multiplier_mfa: 1.5, " +
                "multiplier_oauth_1_year: 1.5, multiplier_oauth_5_years: 3, multiplier_plus: 50, " +
                "multiplier_pro: 200, threshold_1_year_ms: 31536000000, threshold_2_years_ms: 63072000000, " +
                "threshold_5_years_ms: 157680000000, threshold_7_days_ms: 1728000000, weight_new_account: 0.01"
        )
        XCTAssertEqual(viewModel.errorMessage, message)
        XCTAssertEqual(viewModel.conflicts[Self.saved]?.related.count, 17)
        let sut = NativeDynamicConfigSurface(viewModel: viewModel)
        XCTAssertNoThrow(try sut.inspect().find(text: message))
        XCTAssertNoThrow(try sut.inspect().find(text: "Stored value: 3456000000"))
        XCTAssertNoThrow(try sut.inspect().find(button: "Try Again"))

        try await viewModel.retry(field: savedField(viewModel))

        let body = try XCTUnwrap(CannedFeedURLProtocol.capturedBodies.compactMap { $0 }.last)
        let sent = try XCTUnwrap(JSONSerialization.jsonObject(with: Data(body.utf8)) as? [String: [String: Int]])
        XCTAssertEqual(sent, ["config": [Self.saved: 1_296_000_000], "expected": [Self.saved: 3_456_000_000]])
    }

    func testRelatedSettingsKeepTheirOrderAndFollowTheLanguageWhileTheSavedValueIsUnchanged() async throws {
        let viewModel = try await refused(current: #"{"zeta":true,"mode":"off","gone":null,"alpha":"b"}"#)

        XCTAssertEqual(viewModel.errorMessage, sentence("off, zeta: Enabled, alpha: b"))
        let french = Locale(identifier: "fr")
        let message = try XCTUnwrap(viewModel.errorMessage)
        let enabled = UiMessages.string(.nativeSwiftDynamicConfigFeatureFlagsEnabled, locale: french)
        XCTAssertTrue(UiMessages.string(message, locale: french).contains("off, zeta: \(enabled), alpha: b"))
    }

    func testConflictWithoutTheSavedFieldReportsAFailedUpdate() async throws {
        let viewModel = try await refused(current: #"{"note":"b"}"#)

        XCTAssertTrue(viewModel.conflicts.isEmpty)
        XCTAssertEqual(viewModel.errorMessage, "Failed to update dynamic config")
    }

    func testAnotherNamespaceDropsTheRelatedSettings() async throws {
        let viewModel = try await refused(current: #"{"mode":"off","note":"b"}"#)
        CannedFeedURLProtocol.queuedHandlers[Self.path] = try [(voteWeights(), 200, 0)]

        await viewModel.select("vote-weight-config")

        XCTAssertTrue(viewModel.conflicts.isEmpty)
        XCTAssertNil(viewModel.errorMessage)
    }

    private func refused(current: String) async throws -> NativeDynamicConfigViewModel {
        let namespace = """
        {"namespace":{"namespace":"text","label":"Text","description":"Text","field_count":1,"can_view":true,
        "can_update":true,"config":{"mode":"off"},"fields":[
        {"name":"mode","type":"string","description":"Mode","value":"off"}]}}
        """
        let conflict = #"{"code":"DYNAMIC_CONFIG_CONFLICT","current":\#(current)}"#
        CannedFeedURLProtocol.queuedHandlers[Self.otherPath] = [
            (Data(namespace.utf8), 200, 0),
            (Data(conflict.utf8), 409, 0)
        ]
        let viewModel = makeViewModel()
        await viewModel.select("text")
        viewModel.drafts["mode"] = "observe"
        let field = try XCTUnwrap(viewModel.selectedNamespace?.fields.first)
        await viewModel.saveDraft(field: field)
        return viewModel
    }

    /// The settings the conflict fixture names, with the saved field as it was before another admin.
    private func voteWeights() throws -> Data {
        let body = try JSONSerialization.jsonObject(with: ApiFixtureLoader.data(Self.fixture))
        let current = try XCTUnwrap((body as? [String: Any])?["current"] as? [String: NSNumber])
        var config = current
        config[Self.saved] = 2_592_000_000
        let fields = config.keys.sorted().map { name -> [String: Any] in
            ["name": name, "type": "number", "description": name, "value": config[name] ?? 0]
        }
        let namespace: [String: Any] = [
            "namespace": "vote-weight-config", "label": "Vote weights", "description": "Vote weights",
            "field_count": fields.count, "can_view": true, "can_update": true, "config": config, "fields": fields
        ]
        return try JSONSerialization.data(withJSONObject: ["namespace": namespace])
    }

    private func savedField(_ viewModel: NativeDynamicConfigViewModel) throws -> DynamicConfigField {
        try XCTUnwrap(viewModel.selectedNamespace?.fields.first { $0.name == Self.saved })
    }

    private func sentence(_ value: String) -> String {
        "Another admin changed this setting or a related setting. " +
            "The current value is \(value). Review it before saving again."
    }

    private func makeViewModel() -> NativeDynamicConfigViewModel {
        NativeDynamicConfigViewModel(client: APIClient(
            config: .init(baseURL: URL(string: "https://example.test")!),
            protocolClasses: [CannedFeedURLProtocol.self],
            bootstrapSession: false
        ))
    }
}
