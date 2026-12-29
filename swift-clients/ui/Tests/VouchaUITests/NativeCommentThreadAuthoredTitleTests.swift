import Foundation
import SwiftUI
import ViewInspector
@testable import VouchaFeatures
import VouchaLocalization
import VouchaModels
import XCTest

@MainActor
final class NativeCommentThreadAuthoredTitleTests: XCTestCase {
    func testRevealingAFoldedCommentAppliesOnlyToThisPostAndPage() throws {
        for (reason, text) in [
            ("blocked", "Comment from someone you blocked"),
            ("muted", "Comment from someone you muted")
        ] {
            var post = makePost()
            post.commentFoldReason = reason
            let page = CommentReveals()
            var row = makeSection(title: "Hidden author", post: post, isRoot: false)
            row.reveals = page
            XCTAssertNoThrow(try row.inspect().find(text: text))
            XCTAssertThrowsError(try row.inspect().find(text: "Hidden author"))
            try row.inspect().find(button: "Show comment").tap()
            var trail = makeSection(title: "Hidden author", post: post, isRoot: false)
            trail.reveals = page
            XCTAssertNoThrow(try trail.inspect().find(text: "Hidden author"))
            XCTAssertNotNil(CommentReveals().reason(for: post))
            var anonymous = makePost(anonymous: true)
            anonymous.commentFoldReason = reason
            XCTAssertNil(CommentReveals().reason(for: anonymous))
        }
    }

    func testRevealFromAncestorAlsoUpdatesTheMatchingThreadRowOnly() throws {
        let surface = NativeCommentThreadSurface(
            client: nil, routeMatch: nil, currentUserId: "viewer", isSignedIn: true, showSignIn: {}
        )
        var ancestor = makePost(id: "ancestor")
        ancestor.commentFoldReason = "muted"
        var other = makePost(id: "other")
        other.commentFoldReason = "blocked"
        surface.viewModel.rootPost = makePost()
        surface.viewModel.ancestorPosts = [ancestor]
        surface.viewModel.commentTree = [.init(post: ancestor), .init(post: other)]

        func foldedRows() throws -> [String] {
            try surface.inspect().findAll(CommentThreadPostSection.self).compactMap { section in
                guard (try? section.find(button: "Show comment")) != nil else { return nil }
                return try section.actualView().post.id
            }
        }

        XCTAssertEqual(try foldedRows(), ["ancestor", "ancestor", "other"])
        try surface.inspect().find(button: "Show comment").tap()
        XCTAssertEqual(try foldedRows(), ["other"])
        XCTAssertEqual(try surface.inspect().findAll(CommentThreadPostSection.self).count, 4)
    }

    func testOnlyRootPostTitleUsesAuthoredLanguageDirection() throws {
        let post = makePost()
        let root = makeSection(title: "عنوان", post: post, isRoot: true)
        let comment = makeSection(title: "كاتب", post: post, isRoot: false)

        XCTAssertEqual(
            try root.inspect().find(text: "عنوان").environment(\.layoutDirection),
            .rightToLeft
        )
        XCTAssertThrowsError(
            try comment.inspect().find(text: "كاتب").environment(\.layoutDirection)
        )
    }

    private func makeSection(title: String, post: Post, isRoot: Bool) -> CommentThreadPostSection {
        CommentThreadPostSection(
            title: .verbatim(title),
            post: post,
            embed: nil,
            pathText: "/discussion/root-1",
            voteChoice: nil,
            isSignedIn: true,
            canCreateVote: true,
            showSignIn: {},
            hideDownCount: false,
            isRoot: isRoot,
            isCollapsed: false,
            onToggleCollapse: {},
            onVote: { _ in },
            onReply: {},
            onQuote: {},
            onSave: {},
            onReport: nil,
            onEdit: nil,
            onDelete: nil,
            onLock: nil,
            isSaved: false
        )
    }

    private func makePost(id: String = "root-1", anonymous: Bool = false) -> Post {
        Post(
            id: id,
            slug: nil,
            postType: .discussion,
            title: "عنوان",
            declaredLanguage: "ar",
            markdown: nil,
            html: nil,
            parentId: nil,
            rootId: nil,
            createdById: "user-1",
            createdAt: Date(timeIntervalSince1970: 10),
            broadcast: .everyone,
            privacy: .public,
            isAnonymous: anonymous,
            communityId: nil,
            clearanceStatus: nil
        )
    }
}
