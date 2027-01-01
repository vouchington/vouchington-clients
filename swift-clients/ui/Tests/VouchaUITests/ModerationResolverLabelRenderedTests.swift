import Foundation
import SwiftUI
import ViewInspector
@testable import VouchaFeatures
import VouchaLocalization
import VouchaModels
import VouchaTestSupport
import XCTest

@MainActor
final class ModerationResolverLabelRenderedTests: NativeRouteSurfaceViewModelTestCase {
    private let locale = Locale.current

    private func resolvedBy() -> String {
        UiMessages.string(.nativeSwiftIntegrityResolvedBy, locale: locale)
    }

    private func notAvailable() -> String {
        UiMessages.string(.nativeSwiftRouteSurfaceNotAvailable, locale: locale)
    }

    func testPlainExcerptWithoutTitleOpensTheExactCommentOnBothCards() throws {
        let path = "/post/thread/comments/reply"
        let text = "**plain** [link](https://example.invalid)"
        let content: [String: Any] = [
            "kind": "comment", "text": "", "declared_language": "en", "lingua_rs_detected_language": NSNull(),
            "preview": [
                "text": text, "truncated": true, "declared_language": NSNull(), "lingua_rs_detected_language": "ar"
            ] as [String: Any]
        ]
        var opened: [String] = []
        let staff = try staffCard(onNavigate: { opened.append($0) }) { original in
            var report = original
            report["target_content"] = content
            report["target_path"] = path
            report["target_available"] = true
            return report
        }
        let open = UiMessages.string(.nativeSwiftIntegrityOpenTarget, locale: locale)
        XCTAssertEqual(try staff.inspect().find(text: text).environment(\.layoutDirection), .rightToLeft)
        try staff.inspect().find(button: open).tap()
        var json = try XCTUnwrap(JSONSerialization.jsonObject(
            with: ApiFixtureLoader.data("native.community.pending-reports.paginated")
        ) as? [String: Any])
        var reports = try XCTUnwrap(json["reports"] as? [[String: Any]])
        reports[0]["target_content"] = content
        reports[0]["target_path"] = path
        reports[0]["target_available"] = true
        json["reports"] = reports
        let decoded = try JSONDecoder.vouchaFixtureDecoder.decode(
            CommunityPendingReportsResponse.self, from: JSONSerialization.data(withJSONObject: json)
        )
        let model = try CommunityDetailViewModel(client: makeClient(), slug: "builders", initialTab: .moderation)
        model.pendingReportPagination.reset(items: decoded.reports)
        let community = CommunityWorkspaceSurface(viewModel: model, onNavigate: { opened.append($0) })
        XCTAssertEqual(try community.inspect().find(text: text).environment(\.layoutDirection), .rightToLeft)
        try community.inspect().find(button: open).tap()
        XCTAssertEqual(opened, [path, path])
    }

    func testReportedNoteIsSeparatePlainTextForStaffOnly() throws {
        let text = "<b>مرحبا</b>"
        let card = try staffCard { row in
            var patched = row
            patched["reported_note"] = text
            patched["note"] = "Reporter comment"
            return patched
        }
        XCTAssertNoThrow(try card.inspect().find(text: text))
        var json = try XCTUnwrap(JSONSerialization.jsonObject(
            with: ApiFixtureLoader.data("native.community.pending-reports.paginated")
        ) as? [String: Any])
        var reports = try XCTUnwrap(json["reports"] as? [[String: Any]])
        reports[0]["reported_note"] = text
        reports[0]["automatic_judgement_enabled"] = true
        json["reports"] = reports
        let decoded = try JSONDecoder.vouchaFixtureDecoder.decode(
            CommunityPendingReportsResponse.self, from: JSONSerialization.data(withJSONObject: json)
        )
        let report = try XCTUnwrap(decoded.reports.first)
        let staff = CommunityPendingReportCard(report: report, isStaff: true) { _ in }
        let member = CommunityPendingReportCard(report: report) { _ in }
        XCTAssertNoThrow(try staff.inspect().find(text: text))
        XCTAssertThrowsError(try member.inspect().find(text: text))
    }

    func testUnavailableCommunityReportShowsTitleAndPreviewWithoutAnOpenButton() throws {
        var json = try XCTUnwrap(JSONSerialization.jsonObject(
            with: ApiFixtureLoader.data("native.community.pending-reports.paginated")
        ) as? [String: Any])
        var reports = try XCTUnwrap(json["reports"] as? [[String: Any]])
        reports[0]["target_content"] = [
            "kind": "comment", "text": "Discussion title", "declared_language": "en",
            "lingua_rs_detected_language": NSNull(),
            "preview": [
                "text": "Archived excerpt", "truncated": true, "declared_language": "ar",
                "lingua_rs_detected_language": "fr"
            ] as [String: Any]
        ] as [String: Any]
        reports[0]["target_available"] = false
        reports[0]["target_path"] = "/post/old"
        json["reports"] = reports
        let decoded = try JSONDecoder.vouchaFixtureDecoder.decode(
            CommunityPendingReportsResponse.self, from: JSONSerialization.data(withJSONObject: json)
        )
        let card = CommunityPendingReportCard(report: decoded.reports[0]) { _ in XCTFail("Unavailable target") }
        let inspection = try card.inspect()
        XCTAssertEqual(try inspection.find(text: "Discussion title").environment(\.layoutDirection), .leftToRight)
        XCTAssertEqual(try inspection.find(text: "Archived excerpt").environment(\.layoutDirection), .rightToLeft)
        XCTAssertNoThrow(try inspection.find(text: "Discussion title"))
        XCTAssertNoThrow(try inspection.find(text: "spam"))
        XCTAssertNoThrow(try inspection.find(text: "Archived excerpt"))
        XCTAssertThrowsError(try inspection.find(button: UiMessages.string(
            .nativeSwiftIntegrityOpenTarget,
            locale: locale
        )))
    }

    private func staffCard(onNavigate: @escaping (String) -> Void = { _ in
    }, patch: ([String: Any]) -> [String: Any]) throws -> StaffModerationReportCard {
        var root = try XCTUnwrap(JSONSerialization.jsonObject(
            with: ModerationReportsTestFixtures.staffFlat
        ) as? [String: Any])
        let first = try XCTUnwrap((root["results"] as? [[String: Any]])?.first)
        root["results"] = [patch(first)]
        let decoded = try JSONDecoder.vouchaFixtureDecoder.decode(
            StaffFlatModerationReportsResponse.self,
            from: JSONSerialization.data(withJSONObject: root)
        )
        return try StaffModerationReportCard(
            report: XCTUnwrap(decoded.reports.first),
            viewModel: ModerationReportsViewModel(client: nil, viewerTier: .administrator),
            onNavigate: onNavigate,
            onConfirm: { _ in }
        )
    }

    func testIntegrityFlagNamesTheResolverByDeletionState() throws {
        let model = ReportIntegrityViewModel(service: nil, viewerTier: .administrator)
        for (deleted, name) in [(false, "Unnamed user"), (true, "Deleted user")] {
            var flag = try IntegrityTestSupport.reportFlag(resolution: "dismissed")
            flag.resolverIsDeleted = deleted
            let card = ReportIntegrityFlagCard(
                viewModel: model, flag: flag, onNavigate: { _ in }, onRequestPenalty: {}
            )
            XCTAssertNoThrow(try card.inspect().find(text: name))
        }
    }

    func testReportNamesUnnamedAndDeletedAccountsSeparately() throws {
        for (deleted, name) in [(false, "Unnamed user"), (true, "Deleted user")] {
            let card = try staffCard { report in
                var report = report
                report["reviewed_at"] = "2026-06-02T12:00:00.000Z"
                report["status"] = "reviewed"
                for role in ["reporter", "resolver"] {
                    report[role + "_display_name"] = NSNull()
                    report[role + "_username"] = NSNull()
                    report[role + "_is_deleted"] = deleted
                }
                report["community_ban_evasion"] = [
                    "community_id": "community", "community_slug": "example",
                    "source_user_id": "source", "source_display_name": NSNull(),
                    "source_username": NSNull(), "source_is_deleted": deleted,
                    "score": 0.85, "flagged_at": "2026-06-01T12:00:00.000Z"
                ] as [String: Any]
                return report
            }
            let inspection = try card.inspect()
            XCTAssertNoThrow(try inspection.find(text: "Reporter: \(name)"))
            XCTAssertNoThrow(try inspection.find(text: name))
            let matched = UiMessages.string(
                .nativeSwiftModerationReportsMatchedAccount, parameters: ["account": name], locale: locale
            )
            XCTAssertNoThrow(try inspection.find(text: matched))
        }
    }

    func testPurgedSourceRendersUnavailableAndKeepsTheStaffReport() throws {
        let card = try staffCard { original in
            var report = original
            report["community_ban_evasion"] = [
                "community_id": "c1", "community_slug": "builders", "source_user_id": "",
                "source_username": NSNull(), "source_display_name": NSNull(), "source_is_deleted": NSNull(),
                "score": 0.7, "flagged_at": "2026-06-01T12:00:00.000Z"
            ] as [String: Any]
            return report
        }
        let expected = UiMessages.string(
            .nativeSwiftModerationReportsMatchedAccount, parameters: ["account": notAvailable()], locale: locale
        )
        XCTAssertNoThrow(try card.inspect().find(text: expected))
    }

    func testReviewedReportShowsResolverDisplayNameAndReporterDisplayName() throws {
        let card = try staffCard { report in
            var report = report
            report["reviewed_at"] = "2026-06-02T12:00:00.000Z"
            report["status"] = "reviewed"
            report["resolver_display_name"] = "Mina Moderator"
            report["resolver_username"] = "mina"
            report["reporter_display_name"] = "Alice Reporter"
            return report
        }
        let inspection = try card.inspect()
        XCTAssertNoThrow(try inspection.find(text: resolvedBy()))
        XCTAssertNoThrow(try inspection.find(text: "Mina Moderator"))
        XCTAssertNoThrow(try inspection.find(text: "Reporter: Alice Reporter"))
    }

    func testReviewedReportFallsBackWhenResolverIsMissingAndPendingHidesRow() throws {
        let reviewed = try staffCard { report in
            var report = report
            report["reviewed_at"] = "2026-06-02T12:00:00.000Z"
            report["status"] = "reviewed"
            return report
        }
        XCTAssertNoThrow(try reviewed.inspect().find(text: resolvedBy()))
        XCTAssertNoThrow(try reviewed.inspect().find(text: notAvailable()))
        let pending = try staffCard { $0 }
        XCTAssertThrowsError(try pending.inspect().find(text: resolvedBy()))
    }

}
