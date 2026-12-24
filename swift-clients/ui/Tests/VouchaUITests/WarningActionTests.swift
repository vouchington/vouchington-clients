import Foundation
import ViewInspector
import VouchaAPI
@testable import VouchaFeatures
import VouchaTestSupport
import XCTest

@MainActor
final class WarningActionTests: NativeRouteSurfaceViewModelTestCase {
    private let reportsPath = "/api/v1/reports"
    private let warningsPath = "/api/v1/admin/warnings"

    func testStaffWarnsAReportWithNoTargetUserAndRemovesItOnce() async throws {
        CannedFeedURLProtocol.handlers[reportsPath] = try (reports(ids: ["warn", "other"]), 200)
        CannedFeedURLProtocol.handlers[warningsPath] = try (nullIdReply(), 201)
        let viewModel = try ModerationReportsViewModel(client: makeClient(), viewerTier: .siteModerator)
        await viewModel.updateMode(.flat)

        await viewModel.perform(.warn(reason: "Spam", publicMessage: nil), reportId: "warn")
        await viewModel.perform(.warn(reason: "Spam", publicMessage: nil), reportId: "warn")

        XCTAssertEqual(viewModel.staffReports.map(\.id), ["other"])
        XCTAssertNil(viewModel.actionErrors["warn"])
        XCTAssertEqual(CannedFeedURLProtocol.capturedPathCount(warningsPath), 1)
        let body = try lastBody()
        XCTAssertEqual(Set(body.keys), ["reason", "reportId", "resolveReport"])
        XCTAssertEqual(body["reportId"] as? String, "warn")
        XCTAssertEqual(body["resolveReport"] as? Bool, true)
    }

    func testFailedStaffWarningKeepsTheTextAndTheReportUntilItSucceeds() async throws {
        CannedFeedURLProtocol.handlers[reportsPath] = try (reports(ids: ["warn"]), 200)
        CannedFeedURLProtocol.handlers[warningsPath] = (Data("{}".utf8), 500)
        let viewModel = try ModerationReportsViewModel(client: makeClient(), viewerTier: .siteModerator)
        await viewModel.updateMode(.flat)

        await viewModel.perform(.warn(reason: "Spam", publicMessage: "Stop."), reportId: "warn")

        XCTAssertEqual(viewModel.staffReports.map(\.id), ["warn"])
        XCTAssertNotNil(viewModel.actionErrors["warn"])
        XCTAssertEqual(
            viewModel.failedWarningDrafts["warn"],
            ModerationReportWarningDraft(reason: "Spam", publicMessage: "Stop.")
        )

        CannedFeedURLProtocol.handlers[warningsPath] = try (nullIdReply(), 201)
        await viewModel.perform(.warn(reason: "Spam", publicMessage: "Stop."), reportId: "warn")

        XCTAssertTrue(viewModel.staffReports.isEmpty)
        XCTAssertNil(viewModel.failedWarningDrafts["warn"])
    }

    func testStaffOffersNoWarningWhereNobodyCanBeWarned() async throws {
        CannedFeedURLProtocol.handlers[reportsPath] = try (reports(ids: ["feed"], entityType: "rss_feed_item"), 200)
        let viewModel = try ModerationReportsViewModel(client: makeClient(), viewerTier: .administrator)
        await viewModel.updateMode(.flat)

        let report = try XCTUnwrap(viewModel.staffReports.first)

        XCTAssertFalse(viewModel.actionIsAllowed(.warn(reason: "Spam", publicMessage: nil), for: report))
    }

    func testCommunityWarningSendsItsOneTarget() async throws {
        let viewModel = try CommunityDetailViewModel(client: makeClient(), slug: "builders", initialTab: .moderation)

        await viewModel.issueCommunityWarning(target: .report("report-1"), reason: " Spam ", resolveReport: true)
        let report = try lastBody(path: "/api/v1/communities/builders/warnings")
        await viewModel.issueCommunityWarning(target: .user("user-2"), reason: "Spam", resolveReport: true)
        let person = try lastBody(path: "/api/v1/communities/builders/warnings")

        XCTAssertEqual(Set(report.keys), ["reason", "reportId", "resolveReport"])
        XCTAssertEqual(report["reason"] as? String, "Spam")
        XCTAssertEqual(Set(person.keys), ["reason", "userId", "resolveReport"])
    }

    func testCommunityWarnButtonIsDisabledUntilATargetIsTyped() throws {
        let viewModel = try CommunityDetailViewModel(client: makeClient(), slug: "builders", initialTab: .moderation)

        let button = try CommunityModerationAdminControls(viewModel: viewModel, isSignedIn: true, showSignIn: {})
            .inspect().find(button: "Warn")

        XCTAssertTrue(button.isDisabled())
    }

    /// Pending staff reports that do not name a target user.
    private func reports(ids: [String], entityType: String = "post") throws -> Data {
        var root = try object(ModerationReportsTestFixtures.staffFlat(ids: ids))
        root["results"] = try XCTUnwrap(root["results"] as? [[String: Any]]).map { report in
            var report = report
            report["entity_type"] = entityType
            report["target_user_id"] = NSNull()
            return report
        }
        return try JSONSerialization.data(withJSONObject: root)
    }

    private func nullIdReply() throws -> Data {
        var root = try object(ModerationReportsTestFixtures.warning)
        var warning = try XCTUnwrap(root["warning"] as? [String: Any])
        for key in ["user_id", "case_id", "report_id"] {
            warning[key] = NSNull()
        }
        root["warning"] = warning
        return try JSONSerialization.data(withJSONObject: root)
    }

    private func object(_ data: Data) throws -> [String: Any] {
        try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
    }

    private func lastBody(path: String? = nil) throws -> [String: Any] {
        let index = try XCTUnwrap(CannedFeedURLProtocol.capturedURLs.lastIndex { $0.path == (path ?? warningsPath) })
        let body = try XCTUnwrap(CannedFeedURLProtocol.capturedBodies[index])
        return try object(Data(body.utf8))
    }
}
