import Foundation
import SwiftUI
import ViewInspector
@testable import VouchaFeatures
import VouchaModels
import VouchaTestSupport
import XCTest

/// Feed, saved-post, referral and thread screens name a named account, one with only a display name,
/// one without any name, one missing from the response, and an anonymous post, never by ID.
@MainActor
final class AccountNameFeedTests: NativeRouteSurfaceViewModelTestCase {
    private let authors = ["named", "display", "unnamed", "deleted", "anonymous"]

    func testFeedRowsNameAuthorsAndSharersOnTheFirstAndLaterPages() async throws {
        CannedFeedURLProtocol.queuedHandlers["/api/v1/feeds/posts/any"] = try [
            (feedPage(authors, more: true), 200, 0),
            (feedPage(["shared-named", "shared-unnamed", "shared-missing"], more: false), 200, 0)
        ]
        let viewModel = try NativeRouteSurfaceViewModel(entry: entry(for: .feedPosts), client: makeClient())

        await viewModel.load()
        await viewModel.loadMoreForwardRows()

        XCTAssertEqual(viewModel.rows.map(\.detail), [
            "By testuser", "By Display Name", "Discussion", "Discussion", "Discussion",
            "Shared by sharer", "By testuser", "By testuser"
        ])
    }

    func testSavedPostRowsNameAuthorsOnTheFirstAndLaterPages() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/my/identity"] = (
            PrivateUserTestFixture.identityEnvelope(id: "user-1", username: "test-user"), 200
        )
        CannedFeedURLProtocol.queuedHandlers["/api/v1/users/user-1/posts/saved"] = try [
            (savedPage(Array(authors.prefix(2)), more: true), 200, 0),
            (savedPage(Array(authors.dropFirst(2)), more: false), 200, 0)
        ]
        let route = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/my/posts/saved"))
        let viewModel = try NativeRouteSurfaceViewModel(
            entry: route.entry, client: makeClient(), routeMatch: route.match
        )

        await viewModel.load()
        await viewModel.loadMoreBookmarkRows()

        XCTAssertEqual(viewModel.bookmarkRows.map { uiEnglish($0.detail) }, [
            "testuser", "Display Name", "Discussion", "Discussion", "Discussion"
        ])
    }

    func testReferralFeedNamesOwnersOnTheFirstAndLaterPages() async throws {
        CannedFeedURLProtocol.queuedHandlers["/api/v1/feeds/referral_links/follow_users"] = try [
            (referralPage(["named", "display"], more: true), 200, 0),
            (referralPage(["unnamed", "missing"], more: false), 200, 0)
        ]
        let viewModel = try NativeRouteSurfaceViewModel(entry: entry(for: .feedReferralLinks), client: makeClient())

        await viewModel.load()
        await viewModel.loadMoreForwardRows()

        XCTAssertEqual(viewModel.rows.map(\.detail), [
            "testuser", "Display Name", "Deleted user", "Referral link"
        ])
    }

    func testMyReferralLinksShowNoOwner() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/referral-links"] = try (referralPage(["named"], more: false), 200)
        let route = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/my/referral-links"))
        let viewModel = try NativeRouteSurfaceViewModel(
            entry: route.entry, client: makeClient(), routeMatch: route.match
        )

        let rows = try await viewModel.loadReferralPage(client: makeClient(), after: nil).rows

        XCTAssertEqual(rows.map(\.row.detail), ["Referral link"])
    }

    func testPostWithoutTextShowsNoIdAsItsBody() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/posts/post-1"] = (
            Data(#"{"post":{"id":"post-1","post_type":"link","title":"Bare","created_by_id":"user-1"}}"#.utf8), 200
        )
        let route = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/discussion/post-1"))
        let viewModel = try NativeRouteSurfaceViewModel(
            entry: route.entry, client: makeClient(), routeMatch: route.match
        )

        let rows = try await viewModel.loadPostRows(for: .postDetail, client: makeClient())

        XCTAssertEqual(rows.map(\.detail), [""])
    }

    func testHydratedPostEntityDoesNotStandTheAuthorIdInForItsText() throws {
        let response = try JSONDecoder.vouchaFixtureDecoder.decode(
            NativeGenericListResponse.self,
            from: Data("""
            {"results":[{"id":"post-1"}],
             "posts":{"post-1":{"id":"post-1","post_type":"link","created_by_id":"user-1"}}}
            """.utf8)
        )

        let entity = try response.hydratedEntity(for: XCTUnwrap(response.results.first))

        XCTAssertNil(entity.description)
        XCTAssertNil(entity.summary)
    }

    func testThreadAuthorsFollowTheWeb() throws {
        let cases: [(Post, String)] = try [
            (post(user: user(username: "testuser")), "testuser"),
            (post(user: user(username: "testuser", displayName: "Display Name")), "Display Name"),
            (post(user: user()), "Deleted user"),
            (post(user: nil), "Deleted"),
            (post(user: nil, createdById: nil, isAnonymous: true), "Anonymous"),
            (post(user: nil, createdById: "viewer", isAnonymous: true), "Anonymous"),
            (post(user: nil, createdById: "viewer"), "You")
        ]

        for (post, expected) in cases {
            XCTAssertEqual(uiEnglish(AccountNamePresentation.author(of: post, viewerId: "viewer")), expected)
        }
    }

    func testCommentHeaderRendersTheAccountNameAndNoId() throws {
        let section = try CommentThreadPostSection(
            title: .verbatim("Comment"), post: post(user: user(), createdById: "user-9"), embed: nil,
            pathText: "/discussion/post", voteChoice: nil, isSignedIn: true,
            canCreateVote: true, showSignIn: {}, hideDownCount: false,
            isRoot: true, isCollapsed: false, onToggleCollapse: {}, onVote: { _ in },
            onReply: {}, onQuote: {}, onSave: {}, onReport: nil, onEdit: nil,
            onDelete: nil, onLock: nil, isSaved: false
        )

        let view = try section.environment(\.locale, uiEnglishTestLocale).inspect()

        XCTAssertNoThrow(try view.find(text: "Deleted user"))
        XCTAssertThrowsError(try view.find(text: "user-9"))
    }

    private func user(username: String? = nil, displayName: String? = nil) throws -> PublicUser {
        let data = try JSONSerialization.data(withJSONObject: [
            "id": "user-9",
            "username": username as Any? ?? NSNull(),
            "display_account": displayName.map { ["name": $0] } as Any? ?? NSNull()
        ])
        return try JSONDecoder.vouchaFixtureDecoder.decode(PublicUser.self, from: data)
    }

    private func post(user: PublicUser?, createdById: String? = "user-9", isAnonymous: Bool = false) -> Post {
        Post(
            id: "post", slug: "post", postType: .discussion, title: "Discussion", markdown: nil,
            html: nil, parentId: nil, rootId: nil, createdById: createdById,
            createdAt: Date(timeIntervalSince1970: 0), broadcast: nil, privacy: .public,
            isAnonymous: isAnonymous, communityId: nil, clearanceStatus: nil,
            election: nil, createdBy: user
        )
    }

    private func summary(_ author: String) -> [String: Any] {
        var post: [String: Any] = ["id": author, "post_type": "discussion", "title": author]
        post["is_anonymous"] = author == "anonymous"
        post["created_by_id"] = author == "anonymous" ? NSNull() : "id-\(author)" as Any
        let username = author == "display" || author == "unnamed" ? NSNull() : "testuser" as Any
        let displayAccount = author == "display" ? ["name": "Display Name"] as Any : NSNull()
        post["created_by"] = author == "anonymous" || author == "deleted"
            ? NSNull()
            : ["id": "id-\(author)", "username": username, "display_account": displayAccount] as Any
        return post
    }

    private func feedPage(_ ids: [String], more: Bool) throws -> Data {
        var posts: [String: Any] = [:]
        let results: [[String: Any]] = ids.map { id in
            let shared = id.hasPrefix("shared-")
            var post = summary(shared ? "named" : id)
            post["id"] = id
            posts[id] = post
            var result: [String: Any] = ["entity_id": id, "id": id]
            if shared { result["shared_by_id"] = String(id.dropFirst("shared-".count)) }
            return result
        }
        return try page(results, more: more, extra: [
            "posts": posts,
            "users": [
                "named": ["id": "named", "username": "sharer"],
                "unnamed": ["id": "unnamed", "username": NSNull()]
            ]
        ])
    }

    private func savedPage(_ ids: [String], more: Bool) throws -> Data {
        try page(ids.map { summary($0) }, more: more)
    }

    private func referralPage(_ owners: [String], more: Bool) throws -> Data {
        let results = owners.map { ["id": "link-\($0)", "user_id": $0, "label": $0] }
        return try page(results, more: more, extra: ["users": [
            "named": referralUser("named", username: "testuser", displayName: "Ignored"),
            "display": referralUser("display", displayName: "Display Name"),
            "unnamed": referralUser("unnamed")
        ]])
    }

    private func referralUser(_ id: String, username: String? = nil, displayName: String? = nil) -> [String: Any] {
        [
            "id": id,
            "username": username as Any? ?? NSNull(),
            "display_name": displayName as Any? ?? NSNull(),
            "account_type": NSNull()
        ]
    }

    private func page(_ results: [[String: Any]], more: Bool, extra: [String: Any] = [:]) throws -> Data {
        var root = extra
        root["results"] = results
        root["page_info"] = ["has_next_page": more, "end_cursor": more ? "later" as Any : NSNull()]
        return try JSONSerialization.data(withJSONObject: root)
    }
}
