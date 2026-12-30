import Foundation
import ViewInspector
@testable import VouchaFeatures
import VouchaLocalization
import VouchaTestSupport
import XCTest

@MainActor
final class CommunityReportIdentityTests: NativeRouteSurfaceViewModelTestCase {
    func testStaffSeeIndependentAccountStatesWithoutRetainedNames() async throws {
        for administrator in [true, false] {
            let labels = try await renderedLabels(
                administrator: administrator,
                moderator: !administrator,
                redacted: false
            )
            let name = administrator ? "Deleted user" : "Unnamed user"
            XCTAssertTrue(labels.contains("Reporter: " + name))
            XCTAssertTrue(labels.contains(administrator ? "Unnamed user" : "Deleted user"))
            XCTAssertTrue(labels.contains(UiMessages.string(
                .nativeSwiftModerationReportsMatchedAccount,
                parameters: ["account": name], locale: .current
            )))
            XCTAssertFalse(labels.contains { $0.contains("Former") })
        }
    }

    func testCommunityModeratorAndRedactedReportDoNotRevealStaffFields() async throws {
        for staff in [true, false] {
            let labels = try await renderedLabels(administrator: staff, moderator: false, redacted: staff)
            XCTAssertTrue(labels.contains("Report reason"))
            for hidden in ["Reporter:", "Deleted user", "Unnamed user", "Former", "Resolved by"] {
                XCTAssertFalse(labels.contains { $0.contains(hidden) })
            }
        }
    }

    private func renderedLabels(administrator: Bool, moderator: Bool, redacted: Bool) async throws -> [String] {
        var json = try XCTUnwrap(JSONSerialization.jsonObject(
            with: ApiFixtureLoader.data("native.community.pending-reports.paginated")
        ) as? [String: Any])
        var report = try XCTUnwrap((json["reports"] as? [[String: Any]])?.first)
        report["reason"] = "Report reason"
        var context: [String: Any] = ["community_id": "c1", "community_slug": "builders"]
        if !redacted {
            report["automatic_judgement_enabled"] = true
            report["reporter_is_deleted"] = administrator
            report["reporter_display_name"] = administrator ? "Former reporter" : nil
            report["reporter_username"] = nil
            report["resolver_is_deleted"] = !administrator
            report["resolver_display_name"] = administrator ? nil : "Former resolver"
            context["source_is_deleted"] = administrator
            context["source_username"] = administrator ? "Former source" : nil
        }
        report["community_ban_evasion"] = context
        json["reports"] = [report]
        let path = "/api/v1/communities/builders/reports/pending"
        CannedFeedURLProtocol.handlers[path] = try (JSONSerialization.data(withJSONObject: json), 200)
        let model = try CommunityDetailViewModel(
            client: makeClient(), slug: "builders", initialTab: .moderation,
            isAdministrator: administrator, isSiteModerator: moderator
        )
        model.pendingReportPagination.restoreContinuation(endCursor: "reports-cursor", hasMore: true)
        await model.loadMorePendingReports()
        XCTAssertNil(model.pendingReportPagination.lastError)
        XCTAssertEqual(
            CannedFeedURLProtocol.capturedURLs.last?.query,
            "limit=50&sort=created_at_desc&after=reports-cursor"
        )
        let surface = CommunityWorkspaceSurface(viewModel: model, onNavigate: { _ in })
        return try surface.inspect().findAll(ViewType.Text.self).map { try $0.string() }
    }
}
