import Foundation
import ViewInspector
@testable import VouchaAPI
@testable import VouchaFeatures
@testable import VouchaPersistence
import XCTest

@MainActor
final class DynamicConfigConditionalSaveTests: XCTestCase {
    private static let flagsPath = "/api/v1/dynamic-config/namespaces/feature-flags"

    override func setUp() {
        super.setUp()
        CannedFeedURLProtocol.discardPendingResponses()
        CannedFeedURLProtocol.handlers = [:]
        CannedFeedURLProtocol.queuedHandlers = [:]
        CannedFeedURLProtocol.capturedURLs = []
        CannedFeedURLProtocol.capturedMethods = []
        CannedFeedURLProtocol.capturedBodies = []
        CannedFeedURLProtocol.handlers[Self.flagsPath + "/history"] = (Data(#"{"history":[]}"#.utf8), 200)
    }

    func testConflictKeepsTheDraftAndRetriesOnlyWhenAskedAgainstTheShownValue() async throws {
        queueFlags([("changed", 200), ("conflict", 409), ("no-op", 200)])
        let viewModel = makeViewModel()
        await viewModel.select("feature-flags")

        try await viewModel.saveBoolean(field: fediverse(viewModel), value: false)

        XCTAssertEqual(patchCount, 1)
        try assertLastPatch(value: false, expected: true)
        XCTAssertEqual(viewModel.conflicts["fediverse"]?.requested, .boolean(false))
        XCTAssertEqual(
            viewModel.errorMessage,
            "Another admin changed this setting or a related setting. " +
                "The current value is Disabled. Review it before saving again."
        )
        let sut = NativeDynamicConfigSurface(viewModel: viewModel)
        XCTAssertNoThrow(try sut.inspect().find(text: "Stored value: Disabled"))
        XCTAssertNoThrow(try sut.inspect().find(button: "Try Again"))

        try await viewModel.retry(field: fediverse(viewModel))

        XCTAssertEqual(patchCount, 2)
        try assertLastPatch(value: false, expected: false)
        XCTAssertTrue(viewModel.conflicts.isEmpty)
        XCTAssertNil(viewModel.errorMessage)
    }

    func testRefreshReplacesTheConflictValueWithTheOneJustLoaded() async throws {
        queueFlags([("changed", 200), ("conflict", 409), ("changed", 200), ("no-op", 200)])
        let viewModel = makeViewModel()
        await viewModel.select("feature-flags")
        try await viewModel.saveBoolean(field: fediverse(viewModel), value: false)

        await viewModel.select("feature-flags")

        XCTAssertEqual(viewModel.conflicts["fediverse"]?.current, .boolean(true))
        XCTAssertEqual(viewModel.conflicts["fediverse"]?.requested, .boolean(false))
        try await viewModel.retry(field: fediverse(viewModel))
        try assertLastPatch(value: false, expected: true)
    }

    func testSavedWithoutHistoryReloadsTheSavedValueWithoutSavingAgain() async throws {
        queueFlags([("no-op", 200), ("saved-without-history", 500), ("changed", 200)])
        try await assertSavedWithoutHistory()
    }

    func testSavedWithoutHistoryShowsTheSavedValueWhenTheReloadFails() async throws {
        queueFlags([("no-op", 200), ("saved-without-history", 500), ("saved-without-history", 503)])
        try await assertSavedWithoutHistory()
    }

    func testSavedWithoutHistoryKeepsReportingTheMissingEntryWhenTheHistoryReloadFails() async throws {
        queueFlags([("no-op", 200), ("saved-without-history", 500), ("changed", 200)])
        CannedFeedURLProtocol.queuedHandlers[Self.flagsPath + "/history"] = [
            (Data(#"{"history":[]}"#.utf8), 200, 0),
            (Data("{}".utf8), 503, 0)
        ]
        try await assertSavedWithoutHistory()
    }

    func testSavedWithoutHistoryKeepsNewerValuesOfOtherSharedFlagsWhenTheReloadFails() async throws {
        queueFlags([("no-op", 200), ("saved-without-history", 500), ("saved-without-history", 503)])
        let featureFlags = makeFeatureFlags()
        let viewModel = makeViewModel(featureFlags: featureFlags)
        await viewModel.select("feature-flags")
        featureFlags.applyRemote(["fediverse": false, "memberships": true])

        try await viewModel.saveBoolean(field: fediverse(viewModel), value: true)

        XCTAssertEqual(featureFlags.remote, ["fediverse": true, "memberships": true])
    }

    private func assertSavedWithoutHistory() async throws {
        let featureFlags = makeFeatureFlags()
        let viewModel = makeViewModel(featureFlags: featureFlags)
        await viewModel.select("feature-flags")

        try await viewModel.saveBoolean(field: fediverse(viewModel), value: true)

        XCTAssertEqual(patchCount, 1)
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.filter { $0.path == Self.flagsPath }.count, 3)
        XCTAssertEqual(try fediverse(viewModel).value, .boolean(true))
        XCTAssertEqual(featureFlags.effective["fediverse"], true)
        XCTAssertEqual(viewModel.errorMessage, "The setting changed, but its history entry is missing.")
    }

    private var patchCount: Int {
        CannedFeedURLProtocol.capturedMethods.filter { $0 == "PATCH" }.count
    }

    private func queueFlags(_ replies: [(String, Int)]) {
        CannedFeedURLProtocol.queuedHandlers[Self.flagsPath] = replies.map { outcome, status in
            (ApiFixtureLoader.data("native.dynamic-config.update." + outcome), status, 0)
        }
    }

    private func fediverse(_ viewModel: NativeDynamicConfigViewModel) throws -> DynamicConfigField {
        try XCTUnwrap(viewModel.selectedNamespace?.fields.first { $0.name == "fediverse" })
    }

    private func assertLastPatch(value: Bool, expected: Bool) throws {
        let body = try XCTUnwrap(CannedFeedURLProtocol.capturedBodies.compactMap { $0 }.last)
        let object = try XCTUnwrap(JSONSerialization.jsonObject(with: Data(body.utf8)) as? [String: [String: Bool]])
        XCTAssertEqual(object, ["config": ["fediverse": value], "expected": ["fediverse": expected]])
    }

    private func makeFeatureFlags() -> FeatureFlagState {
        FeatureFlagState(store: FeatureFlagOverrideFileStore(
            fileURL: FileManager.default.temporaryDirectory
                .appendingPathComponent(UUID().uuidString, isDirectory: true)
                .appendingPathComponent("feature-flags.json")
        ))
    }

    private func makeViewModel(featureFlags: FeatureFlagState? = nil) -> NativeDynamicConfigViewModel {
        NativeDynamicConfigViewModel(
            client: APIClient(
                config: .init(baseURL: URL(string: "https://example.test")!),
                protocolClasses: [CannedFeedURLProtocol.self],
                bootstrapSession: false
            ),
            onNamespaceUpdated: { featureFlags?.applyGlobalNamespace($0, savedField: $1) }
        )
    }
}
