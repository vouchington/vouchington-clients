import Foundation
import ViewInspector
@testable import VouchaAPI
@testable import VouchaFeatures
@testable import VouchaModels
@testable import VouchaPersistence
import XCTest

@MainActor
final class DynamicConfigConditionalSaveTests: XCTestCase {
    private static let flagsPath = "/api/v1/dynamic-config/namespaces/feature-flags"
    private static let notApplied = "The setting was saved but is not in effect yet. Reload this page to apply it."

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

    func testSavedNotAppliedReadsAgainAndShowsAValueThatIsNowInEffect() async throws {
        queueFlags([("no-op", 200), ("saved-not-applied", 500), ("changed", 200)])
        try await assertSavedNotApplied(shown: true, published: true, error: nil)
    }

    func testSavedNotAppliedKeepsTheMessageAndPublishesNothingWhenTheReadFails() async throws {
        queueFlags([("no-op", 200), ("saved-not-applied", 500), ("saved-not-applied", 503)])
        try await assertSavedNotApplied(shown: true, published: false, error: Self.notApplied)
    }

    func testSavedNotAppliedKeepsTheMessageWhenTheReadShowsTheOldValueInEffect() async throws {
        queueFlags([("no-op", 200), ("saved-not-applied", 500), ("no-op", 200)])
        CannedFeedURLProtocol.queuedHandlers[Self.flagsPath + "/history"] = [
            (Data(#"{"history":[]}"#.utf8), 200, 0),
            (Data("{}".utf8), 503, 0)
        ]
        try await assertSavedNotApplied(shown: false, published: false, error: Self.notApplied)
    }

    func testSavedNotAppliedKeepsOtherSharedFlagsWhenTheReadFails() async throws {
        queueFlags([("no-op", 200), ("saved-not-applied", 500), ("saved-not-applied", 503)])
        let featureFlags = makeFeatureFlags()
        let viewModel = makeViewModel(featureFlags: featureFlags)
        await viewModel.select("feature-flags")
        XCTAssertTrue(featureFlags.applyPublicResponse(
            FeatureFlagsResponse(flags: ["fediverse": false, "memberships": true], overrides: nil),
            for: featureFlags.beginPublicFetch()
        ))

        try await viewModel.saveBoolean(field: fediverse(viewModel), value: true)

        XCTAssertEqual(featureFlags.remote, ["fediverse": false, "memberships": true])
    }

    private func assertSavedNotApplied(shown: Bool, published: Bool, error: String?) async throws {
        let featureFlags = makeFeatureFlags()
        let viewModel = makeViewModel(featureFlags: featureFlags)
        await viewModel.select("feature-flags")
        XCTAssertTrue(featureFlags.applyPublicResponse(
            FeatureFlagsResponse(flags: ["fediverse": false], overrides: nil),
            for: featureFlags.beginPublicFetch()
        ))

        try await viewModel.saveBoolean(field: fediverse(viewModel), value: true)

        XCTAssertEqual(patchCount, 1)
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.filter { $0.path == Self.flagsPath }.count, 3)
        XCTAssertEqual(try fediverse(viewModel).value, .boolean(shown))
        XCTAssertEqual(featureFlags.effective["fediverse"], published)
        XCTAssertEqual(viewModel.errorMessage, error)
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
            onNamespaceUpdated: { featureFlags?.applyGlobalNamespace($0) }
        )
    }
}
