import Foundation
import Observation
import ViewInspector
@testable import VouchaFeatures
import XCTest

extension SettingsNotificationTests {
    func testConflictReloadsBeforeReselectingAndUsesTheLastSavedDays() async throws {
        let path = "/api/v1/my/email-preferences"
        CannedFeedURLProtocol.handlers[path] = (preferences(days: [3, 1], cadence: "selected_days"), 200)
        let model = try NotificationSettingsViewModel(client: makeClient())
        await model.load()
        let surface = SettingsSurface(
            viewModel: SettingsViewModel(client: nil),
            focusedSection: .notifications,
            notificationSettingsViewModel: model
        )
        CannedFeedURLProtocol.handlers[path] = (Data("{}".utf8), 409)
        await model.setDay(5, selected: true)
        try assertWeekdays([1, 3, 5], expecting: [3, 1])
        XCTAssertEqual(model.current?.days, [1, 3])
        XCTAssertTrue(model.daysNeedRefresh)
        let guidance = "This page changed elsewhere. Copy your edits and reload before saving again."
        XCTAssertNoThrow(try surface.notificationSettingsContent.inspect().find(text: guidance))
        XCTAssertTrue(try surface.notificationSettingsContent.inspect().findAll(ViewType.Toggle.self)[6].isDisabled())
        let count = CannedFeedURLProtocol.capturedBodies.count
        await model.setDay(5, selected: true)
        XCTAssertEqual(CannedFeedURLProtocol.capturedBodies.count, count)

        CannedFeedURLProtocol.handlers[path] = (preferences(days: [3], cadence: "selected_days"), 200)
        let refresh = try surface.notificationSettingsContent.inspect().find(button: "Refresh")
        CannedFeedURLProtocol.suspendResponse(path: path)
        defer { CannedFeedURLProtocol.releaseResponse(path: path) }
        try refresh.tap()
        let parked = await CannedFeedURLProtocol.waitForSuspendedResponse(path: path)
        XCTAssertTrue(parked)
        XCTAssertTrue(model.daysNeedRefresh)
        let refreshed = expectation(description: "Successful read clears the weekday conflict")
        withObservationTracking {
            _ = model.daysNeedRefresh
        } onChange: {
            refreshed.fulfill()
        }
        CannedFeedURLProtocol.releaseResponse(path: path)
        await fulfillment(of: [refreshed], timeout: 2)
        XCTAssertFalse(model.daysNeedRefresh)
        XCTAssertEqual(model.current?.days, [3])
        CannedFeedURLProtocol.handlers[path] = (preferences(days: [3, 5]), 200)
        await model.setDay(5, selected: true)
        try assertWeekdays([3, 5], expecting: [3])
        CannedFeedURLProtocol.handlers[path] = (preferences(days: [3, 5, 6]), 200)
        await model.setDay(6, selected: true)
        try assertWeekdays([3, 5, 6], expecting: [3, 5])
        XCTAssertEqual(model.committed?.days, [3, 5, 6])
    }

    private func assertWeekdays(_ days: [Int], expecting previous: [Int]) throws {
        let body = try XCTUnwrap(CannedFeedURLProtocol.capturedBodies.last.flatMap { $0 })
        let values = try JSONDecoder().decode([String: [Int]].self, from: Data(body.utf8))
        XCTAssertEqual(values, [
            "moderation_email_days_of_week": days,
            "expected_moderation_email_days_of_week": previous
        ])
    }
}
