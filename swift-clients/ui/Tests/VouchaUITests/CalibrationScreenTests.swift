import SwiftUI
import ViewInspector
import VouchaAPI
@testable import VouchaFeatures
import VouchaModels
import XCTest

@MainActor
final class CalibrationScreenTests: NativeRouteSurfaceViewModelTestCase {
    private let path = "/api/v1/embedding-calibration"

    private func suggestionButtons(_ screen: CalibrationScreen) throws -> [InspectableView<ViewType.Button>] {
        try screen.inspect().findAll(ViewType.Button.self).filter { button in
            (try? button.labelView().find(text: "Suggested threshold")) != nil
        }
    }

    private func assertReadOnlyMetrics(_ screen: CalibrationScreen) throws {
        for (title, value) in [("Suggested threshold", "0.1251"), ("Precision", "1"), ("Recall", "1")] {
            let metric = try screen.inspect().find(ViewType.LabeledContent.self) {
                try $0.labelView().text().string() == title
            }
            XCTAssertEqual(try metric.text(0).string(), value, title)
        }
        XCTAssertTrue(try suggestionButtons(screen).isEmpty)
    }

    func testOnlyAdministratorsCanOpenCalibrationFromAppeals() throws {
        for admin in [true, false] {
            let view = try ModerationAppealsSurface(
                client: makeClient(), isSignedIn: true, isAdministrator: admin, isSiteModerator: true
            )
            let entries = try view.inspect().findAll(CalibrationButton.self)
            XCTAssertEqual(entries.count, admin ? 1 : 0)
            if let entry = entries.first { try entry.find(button: "Embedding calibration").tap() }
        }
    }

    func testLabelThenConfirmOnlyTheServerSuggestion() async throws {
        let model = try CalibrationModel(client: makeClient())
        let screen = CalibrationScreen(model: model)
        stub("", "report")
        stub("/samples", "sample")
        stub("/labels", "label")
        stub("/applied-thresholds", "apply")
        await model.select(.topic)
        XCTAssertTrue(CannedFeedURLProtocol.capturedURLs.first?.query?.contains("field=topic_distance") == true)
        await model.perform(.sample)
        XCTAssertNoThrow(try screen.inspect().find(text: "Train travel"))
        XCTAssertNil(model.suggestion)
        let pair = try XCTUnwrap(model.report?.rows.first)
        await model.perform(.label(pair.id, .same))
        let threshold = try XCTUnwrap(model.suggestion?.threshold)
        await model.perform(.apply(threshold))
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path + "/applied-thresholds"), 0)
        try XCTUnwrap(suggestionButtons(screen).first).tap()
        XCTAssertNoThrow(try screen.inspect().find(text: "Apply the suggested threshold to all users?"))
        try screen.inspect().find(button: "Cancel").tap()
        XCTAssertNil(model.confirmation)
        model.requestConfirmation()
        try screen.inspect().find(button: "Confirm").tap()
        await model.operation?.value
        XCTAssertTrue(model.applied)
        XCTAssertEqual(model.suggestion?.threshold, threshold)
        XCTAssertNil(model.applicableThreshold)
        XCTAssertEqual(model.suggestion?.precision?.rate, 1)
        XCTAssertEqual(model.suggestion?.recall?.rate, 1)
        XCTAssertNoThrow(try screen.inspect().find(text: "Precision and recall describe this sample only."))
        try assertReadOnlyMetrics(screen)
        model.requestConfirmation()
        XCTAssertNil(model.confirmation)
        await model.perform(.apply(threshold))
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path + "/applied-thresholds"), 1)
        XCTAssertNoThrow(try screen.inspect().find(text: "Threshold applied."))
    }

    func testUnboundSuggestionStaysVisibleWithoutAnApplyAction() async throws {
        let data = ApiFixtureLoader.data("native.calibration.label")
        var response = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
        response["setId"] = NSNull()
        CannedFeedURLProtocol.handlers[path] = try (JSONSerialization.data(withJSONObject: response), 200)
        let model = try CalibrationModel(client: makeClient())
        let screen = CalibrationScreen(model: model)
        await model.select(.topic)
        XCTAssertEqual(model.suggestion?.threshold, 0.1251)
        XCTAssertNil(model.applicableThreshold)
        XCTAssertNoThrow(try screen.inspect().find(text: "Precision and recall describe this sample only."))
        try assertReadOnlyMetrics(screen)
        model.requestConfirmation()
        XCTAssertNil(model.confirmation)
        await model.perform(.apply(0.1251))
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path + "/applied-thresholds"), 0)
    }

    func testRefreshSuggestionOnlyAppearsForAnApplyConflict() async throws {
        let model = try CalibrationModel(client: makeClient())
        let screen = CalibrationScreen(model: model)
        let copy = "Refresh the report before applying the threshold."
        CannedFeedURLProtocol.handlers[path] = (Data(), 409)
        await model.select(.topic)
        XCTAssertNotNil(model.failure)
        XCTAssertThrowsError(try screen.inspect().find(text: copy))

        for status in [409, 503] {
            stub("", "label")
            await model.perform(.report)
            model.requestConfirmation()
            let threshold = try XCTUnwrap(model.confirmation)
            CannedFeedURLProtocol.handlers[path + "/applied-thresholds"] = (Data(), status)
            await model.perform(.apply(threshold))
            XCTAssertNotNil(model.failure)
            if status == 409 {
                XCTAssertNoThrow(try screen.inspect().find(text: copy))
            } else {
                XCTAssertThrowsError(try screen.inspect().find(text: copy))
            }
        }
    }

    func testRefusalAndSessionReplacementDiscardTheConfirmation() async throws {
        let client = try makeClient()
        let model = CalibrationModel(client: client)
        stub("", "label")
        await model.select(.topic)
        model.requestConfirmation()
        let threshold = try XCTUnwrap(model.confirmation)
        CannedFeedURLProtocol.handlers[path + "/applied-thresholds"] = (Data(), 409)
        await model.perform(.apply(threshold))
        XCTAssertNotNil(model.failure)
        XCTAssertNil(model.report)
        XCTAssertNil(model.confirmation)
        await model.perform(.report)
        model.requestConfirmation()
        XCTAssertNotNil(model.confirmation)
        client.fenceSessionRequests()
        await model.perform(.apply(threshold))
        XCTAssertNil(model.report)
        XCTAssertNil(model.confirmation)
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(path + "/applied-thresholds"), 1)
    }

    func testRenderedLabelTapCannotPublishAfterDismissal() async throws {
        let model = try CalibrationModel(client: makeClient())
        let screen = CalibrationScreen(model: model)
        stub("", "sample")
        stub("/labels", "label")
        await model.select(.topic)
        let labels = path + "/labels"
        CannedFeedURLProtocol.suspendResponse(path: labels)
        defer { CannedFeedURLProtocol.releaseResponse(path: labels) }
        try screen.inspect().find(button: "Same").tap()
        let waiting = await CannedFeedURLProtocol.waitForSuspendedResponse(path: labels)
        XCTAssertTrue(waiting)
        let request = try XCTUnwrap(CannedFeedURLProtocol.capturedRequests.last)
        let body = try XCTUnwrap(request.body)
        let payload = try JSONDecoder().decode([String: String].self, from: Data(body.utf8))
        XCTAssertEqual(payload["field"], "topic_distance")
        XCTAssertEqual(payload["label"], "same")
        XCTAssertEqual(payload["id"], model.report?.rows.first?.id)
        let pending = try XCTUnwrap(model.operation)
        model.clear()
        CannedFeedURLProtocol.releaseResponse(path: labels)
        await pending.value
        XCTAssertNil(model.report)
        XCTAssertNil(model.confirmation)
    }

    private func stub(_ suffix: String, _ name: String) {
        CannedFeedURLProtocol.handlers[path + suffix] = (ApiFixtureLoader.data("native.calibration." + name), 200)
    }
}
