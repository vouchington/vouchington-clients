import Foundation
import SwiftUI
import ViewInspector
import VouchaDesignSystem
@testable import VouchaFeatures
import VouchaModels
import XCTest

@MainActor
final class ExperienceSummarySurfaceTests: XCTestCase {
    private let summary = "Bank account · Apply"

    func testCardSummaryFollowsBodyVisibility() throws {
        let approved = try report()
        let rejected = try report(clearanceStatus: .rejected)
        var deleted = approved
        deleted.deletedAt = Date(timeIntervalSince1970: 0)
        for variant in [CardVariant.compact, .expanded] {
            XCTAssertTrue(shows(PostCard(post: approved, variant: variant)))
            XCTAssertFalse(shows(PostCard(post: rejected, variant: variant, currentUserId: "user-1")))
            XCTAssertFalse(shows(PostCard(post: rejected, variant: variant, currentUserId: "other")))
            XCTAssertTrue(shows(PostCard(
                post: rejected, variant: variant, currentUserId: "other", isStaffViewer: true
            )))
            XCTAssertFalse(shows(PostCard(post: deleted, variant: variant)))
            XCTAssertFalse(try shows(PostCard(post: report(placeholderState: "unmoderated"), variant: variant)))
            XCTAssertFalse(try shows(PostCard(post: report(template: nil), variant: variant)))
        }
    }

    func testDetailSummaryFollowsBodyVisibility() throws {
        let rejected = try report(clearanceStatus: .rejected)
        var deleted = try report()
        deleted.deletedAt = Date(timeIntervalSince1970: 0)
        XCTAssertTrue(try shows(section(report())))
        XCTAssertFalse(shows(section(rejected, viewer: "user-1")))
        XCTAssertFalse(shows(section(rejected, viewer: "other")))
        XCTAssertTrue(shows(section(rejected, viewer: "other", isStaff: true)))
        XCTAssertFalse(shows(section(deleted)))
        XCTAssertFalse(try shows(section(report(placeholderState: "unmoderated"))))
        XCTAssertFalse(try shows(section(report(), isRoot: false)))
    }

    func testDetailSummarizesAReportWithoutTemplate() throws {
        let post = try makeExperiencePost(template: nil, details: ["outcome_text": "Worked well"])
        XCTAssertNoThrow(try section(post).inspect().find(text: "Worked well"))
    }

    private func report(
        template: String? = "bank_account",
        placeholderState: String? = nil,
        clearanceStatus: ClearanceStatus = .approved
    ) throws -> Post {
        try makeExperiencePost(
            template: template, details: ["attempt": "apply"],
            placeholderState: placeholderState, clearanceStatus: clearanceStatus
        )
    }

    private func shows(_ view: some View) -> Bool {
        (try? view.inspect().find(text: summary)) != nil
    }

    private func section(
        _ post: Post,
        viewer: String? = nil,
        isStaff: Bool = false,
        isRoot: Bool = true
    ) -> CommentThreadPostSection {
        CommentThreadPostSection(
            title: .verbatim("Report"), post: post, embed: nil,
            pathText: "/experience/post-1", voteChoice: nil, isSignedIn: viewer != nil,
            canCreateVote: true, showSignIn: {}, hideDownCount: false,
            isRoot: isRoot, isCollapsed: false, onToggleCollapse: {}, onVote: { _ in },
            onReply: {}, onQuote: {}, onSave: {}, onReport: nil, onEdit: nil,
            onDelete: nil, onLock: nil, isSaved: false,
            currentUserId: viewer, isStaffViewer: isStaff
        )
    }
}
