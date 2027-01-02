import Foundation
import Observation
import SwiftUI
import ViewInspector
@testable import VouchaAPI
@testable import VouchaFeatures
import VouchaLocalization
import VouchaTestSupport
import XCTest

@MainActor
final class PersonalEvalTests: NativeRouteSurfaceViewModelTestCase {
    private let root = "/api/v1/communities/test-community/personal-evals"
    private let account = "/api/v1/my/eval-provider-keys"
    private let options = ApiFixtureLoader.data("native.personal-evals.options")
    private let unavailable = Data("{}".utf8)

    func testSlotFlagShowsEntryEvenWithoutSlotAndAccessLossClearsIt() async throws {
        let model = try CommunityClassifierSlotModel(client: makeClient(), slug: "test-community")
        let path = "/api/v1/communities/test-community/classifier-slot"
        let enabled = Data(#"{"personal_evals_enabled":true,"classifier_slot":null}"#.utf8)
        CannedFeedURLProtocol.queuedHandlers[path] = [(enabled, 200, 0), (unavailable, 403, 0)]
        await model.refresh()
        let sheet = CommunitySlotSheet(model: model, presented: .constant(true))
        _ = try sheet.inspect().find(button: uiEnglish(.extractedCommunitiesPersonalEvalsTitle))
        await model.refresh()
        XCTAssertThrowsError(try sheet.inspect().find(button: uiEnglish(.extractedCommunitiesPersonalEvalsTitle)))
    }

    func testRunsRequireExplicitActionAndSkippedCasesShowBothReasons() async throws {
        let model = try PersonalEvalModel(client: makeClient(), slug: "test-community")
        CannedFeedURLProtocol.queuedHandlers[root] = [
            (options, 200, 0), (ApiFixtureLoader.data("native.personal-evals.older"), 200, 0),
            (ApiFixtureLoader.data("native.personal-evals.run"), 200, 0), (unavailable, 503, 0)
        ]
        await model.refresh()
        let suite = try XCTUnwrap(model.suites.first)
        let key = try XCTUnwrap(model.keys.first)
        let path = "/api/v1/evals/\(suite.id)/cases"
        CannedFeedURLProtocol.handlers[path] = (ApiFixtureLoader.data("native.personal-evals.cases"), 200)
        await model.loadCases(suite.id)
        let sheet = PersonalEvalSheet(model: model)
        _ = try sheet.inspect().find(text: uiEnglish(.evalsNotRunningRuleActionChanged))
        _ = try sheet.inspect().find(text: uiEnglish(.evalsNotRunningSourceDeleted))
        _ = try sheet.inspect().find(text: uiEnglish(.extractedCommunitiesPersonalEvalsDisclosure))
        XCTAssertThrowsError(try sheet.inspect().find(text: "[source deleted]"))
        await model.refresh(older: true)
        XCTAssertEqual(model.suites.count, 2)
        XCTAssertNil(model.next)
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["GET", "GET", "GET"])
        await model.run(suite, with: key)
        XCTAssertEqual(model.notice, .extractedCommunitiesPersonalEvalsQueued)
        XCTAssertEqual(model.error, .extractedCommunitiesPersonalEvalsRefreshFailed)
        XCTAssertNotNil(model.queued)
        XCTAssertTrue(model.keys.isEmpty)
        await model.run(suite, with: key)
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["GET", "GET", "GET", "POST", "GET"])
    }

    func testRefusalsKeepTheEditorWithoutEchoingOrRepeatingRequests() async throws {
        let model = try PersonalEvalModel(client: makeClient(), slug: "test-community")
        let changed = Data(#"{"code":"EVAL_CASES_RULE_ACTION_CHANGED","message":"fixture-only-demo"}"#.utf8)
        let refused = Data(#"{"message":"fixture-only-demo"}"#.utf8)
        CannedFeedURLProtocol.queuedHandlers[root] = [
            (options, 200, 0), (refused, 400, 0), (changed, 400, 0), (options, 200, 0), (refused, 403, 0)
        ]
        CannedFeedURLProtocol.handlers[root + "/suites"] = (refused, 429)
        await model.refresh()
        let suite = try XCTUnwrap(model.suites.first)
        let key = try XCTUnwrap(model.keys.first)
        await model.save(provider: "openai", key: "fixture-only-demo")
        let sheet = PersonalEvalSheet(model: model)
        _ = try sheet.inspect().find(text: uiEnglish(.nativePersonalEvalsKeyRejected))
        XCTAssertThrowsError(try sheet.inspect().find(text: "fixture-only-demo"))
        model.rule = "Trains"
        model.sample = "Express"
        await model.create()
        XCTAssertEqual(model.error, .sharedRateLimitRetryLater)
        XCTAssertEqual(model.sample, "Express")
        await model.run(suite, with: key)
        XCTAssertEqual(model.error, .evalsCasesRuleActionChanged)
        XCTAssertNil(model.queued)
        XCTAssertEqual(model.keys.first?.id, key.id)
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["GET", "PUT", "POST", "POST"])
        await model.refresh()
        XCTAssertNil(model.error)
        await model.run(suite, with: key)
        XCTAssertNil(model.options)
        XCTAssertTrue(model.keys.isEmpty)
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["GET", "PUT", "POST", "POST", "GET", "POST"])
    }

    func testExplicitSaveAndCreationReloadWithoutStartingAnyRuns() async throws {
        let model = try PersonalEvalModel(client: makeClient(), slug: "test-community")
        CannedFeedURLProtocol.queuedHandlers[root] = [
            (options, 200, 0), (ApiFixtureLoader.data("native.personal-evals.save-key"), 200, 0),
            (options, 200, 0), (options, 200, 0)
        ]
        CannedFeedURLProtocol.handlers[root + "/suites"] = (
            ApiFixtureLoader.data("native.personal-evals.create-suite"),
            200
        )
        await model.refresh()
        await model.save(provider: "openai", key: "short")
        await model.save(provider: "openai", key: "fixture-only-demo")
        XCTAssertEqual(model.notice, .extractedCommunitiesPersonalEvalsSaved)
        model.rule = "Mentions train travel"
        model.sample = "The train leaves at nine."
        model.matches = true
        await model.create()
        XCTAssertEqual(model.notice, .extractedCommunitiesPersonalEvalsCreated)
        XCTAssertTrue(model.sample.isEmpty)
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["GET", "PUT", "GET", "POST", "GET"])
    }

    func testOwnerCanRemoveWithoutCommunityAndSessionChangeInvalidatesAnInflightRead() async throws {
        let client = try makeClient()
        let model = PersonalEvalModel(client: client, slug: nil)
        let owned = ApiFixtureLoader.data("native.personal-evals.my-keys")
        CannedFeedURLProtocol.handlers[account] = (owned, 200)
        await model.refresh()
        let key = try XCTUnwrap(model.keys.first)
        let view = PersonalEvalSheet(model: model)
        _ = try view.inspect().find(button: uiEnglish(.extractedCommunitiesPersonalEvalsRemove))
        XCTAssertThrowsError(try view.inspect().find(button: uiEnglish(.extractedCommunitiesPersonalEvalsSave)))
        CannedFeedURLProtocol.handlers["\(account)/\(key.id)"] = (
            ApiFixtureLoader.data("native.personal-evals.remove-key"),
            200
        )
        CannedFeedURLProtocol.suspendResponse(path: account)
        let remove = Task { await model.remove(key) }
        let held = await CannedFeedURLProtocol.waitForSuspendedResponse(path: account)
        XCTAssertTrue(held)
        await model.remove(key)
        let cleared = expectation(description: "Session ended")
        withObservationTracking { _ = model.ended } onChange: { cleared.fulfill() }
        client.fenceSessionRequests()
        await fulfillment(of: [cleared], timeout: 3)
        CannedFeedURLProtocol.releaseResponse(path: account)
        await remove.value
        XCTAssertTrue(model.keys.isEmpty)
        XCTAssertNil(model.notice)
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["GET", "DELETE", "GET"])
    }
}
