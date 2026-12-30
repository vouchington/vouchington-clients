import Foundation
import ViewInspector
@testable import VouchaFeatures
import VouchaLocalization
import VouchaModels
import VouchaTestSupport
import XCTest

@MainActor
final class CommunityReportIdentityTests: NativeRouteSurfaceViewModelTestCase {
    func testStaffSeeIndependentAccountStatesWithoutRetainedNames() throws {
        for administrator in [true, false] {
            let labels = try renderedLabels(administrator: administrator, moderator: !administrator, redacted: false)
            XCTAssertTrue(labels.contains("Reporter: Deleted user"))
            XCTAssertTrue(labels.contains("Unnamed user"))
            XCTAssertTrue(labels.contains(UiMessages.string(
                .nativeSwiftModerationReportsMatchedAccount,
                parameters: ["account": "Deleted user"], locale: .current
            )))
            XCTAssertFalse(labels.contains { $0.contains("Former") })
        }
    }

    func testCommunityModeratorAndRedactedReportDoNotRevealStaffFields() throws {
        for staff in [true, false] {
            let labels = try renderedLabels(administrator: staff, moderator: false, redacted: staff)
            XCTAssertTrue(labels.contains("Report reason"))
            for hidden in ["Reporter:", "Deleted user", "Unnamed user", "Former", "Resolved by"] {
                XCTAssertFalse(labels.contains { $0.contains(hidden) })
            }
        }
    }

    private func renderedLabels(administrator: Bool, moderator: Bool, redacted: Bool) throws -> [String] {
        var json = try XCTUnwrap(JSONSerialization.jsonObject(
            with: ApiFixtureLoader.data("native.community.pending-reports.paginated")
        ) as? [String: Any])
        var report = try XCTUnwrap((json["reports"] as? [[String: Any]])?.first)
        report["reason"] = "Report reason"
        var context: [String: Any] = ["community_id": "c1", "community_slug": "builders"]
        if !redacted {
            report["automatic_judgement_enabled"] = true
            report["reporter_is_deleted"] = true
            report["reporter_display_name"] = "Former reporter"
            report["resolver_is_deleted"] = false
            context["source_is_deleted"] = true
            context["source_username"] = "Former source"
        }
        report["community_ban_evasion"] = context
        json["reports"] = [report]
        let decoded = try JSONDecoder.vouchaFixtureDecoder.decode(
            CommunityPendingReportsResponse.self, from: JSONSerialization.data(withJSONObject: json)
        )
        let model = try CommunityDetailViewModel(
            client: makeClient(), slug: "builders", initialTab: .moderation,
            isAdministrator: administrator, isSiteModerator: moderator
        )
        model.pendingReportPagination.reset(items: decoded.reports)
        let surface = CommunityWorkspaceSurface(viewModel: model, onNavigate: { _ in })
        return try surface.inspect().findAll(ViewType.Text.self).map { try $0.string() }
    }
}
