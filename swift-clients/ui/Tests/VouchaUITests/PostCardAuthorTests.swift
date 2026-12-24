import Foundation
import SwiftUI
import ViewInspector
import VouchaDesignSystem
@testable import VouchaFeatures
import VouchaModels
import VouchaTestSupport
import XCTest

/// Post cards name their author by username, else display name, and never name the author of an
/// anonymous or deleted post, even when the response carries one.
@MainActor
final class PostCardAuthorTests: NativeRouteSurfaceViewModelTestCase {
    func testBothLayoutsNameTheAuthorOnlyWhenTheWebDoes() throws {
        let cases: [(String, Post, [String])] = try [
            ("username", post(username: "testuser", displayName: "Display Name"), ["By testuser"]),
            ("display name", post(displayName: "Display Name"), ["By Display Name"]),
            ("no name", post(), []),
            ("anonymous", post(username: "testuser", isAnonymous: true), []),
            ("deleted", post(username: "testuser", deletedAt: Date(timeIntervalSince1970: 1)), [])
        ]

        for (label, post, expected) in cases {
            for variant in [CardVariant.compact, .expanded] {
                let card = PostCard(
                    post: post,
                    authorName: AccountNamePresentation.cardAuthor(of: post),
                    variant: variant
                )
                let texts = try strings(in: card)

                XCTAssertEqual(texts.filter { $0.hasPrefix("By ") }, expected, "\(label) \(variant)")
                if expected.isEmpty {
                    XCTAssertFalse(texts.contains { $0.contains("testuser") }, "\(label) \(variant)")
                }
                XCTAssertFalse(texts.contains { $0.contains("user-9") }, "\(label) \(variant)")
            }
        }
    }

    func testFeedCardsNameTheAuthorBesideTheSharerAndHideAnonymousAuthors() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/feeds/posts/any"] = try (feedPage(), 200)
        let model = try PostsListViewModel(client: makeClient())
        await model.reload(accountId: nil)

        let texts = try strings(in: PostsListView(viewModel: model))

        XCTAssertTrue(texts.contains("Shared by sharer"), "\(texts)")
        XCTAssertEqual(texts.filter { $0.hasPrefix("By ") }, ["By testuser"])
        XCTAssertFalse(texts.contains { $0.contains("hidden-author") })
    }

    func testProfilePostRowsReadTheAuthorAsPartOfTheRow() async throws {
        CannedFeedURLProtocol.handlers["/api/v1/users/alice"] = (
            ApiFixtureLoader.data("native.users.profile.default"), 200
        )
        var page = try XCTUnwrap(JSONSerialization.jsonObject(
            with: ApiFixtureLoader.data("native.users.profile.posts.discussions")
        ) as? [String: Any])
        var posts = try XCTUnwrap(page["posts"] as? [String: [String: Any]])
        for key in posts.keys {
            posts[key]?["created_by"] = ["id": "user-abc", "username": "testuser"]
        }
        page["posts"] = posts
        CannedFeedURLProtocol.handlers["/api/v1/posts"] = try (JSONSerialization.data(withJSONObject: page), 200)
        let route = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/user/alice/posts"))
        let viewModel = try NativeRouteSurfaceViewModel(
            entry: route.entry, client: makeClient(), routeMatch: route.match
        )
        await viewModel.load()
        let surface = NativeUserProfileSurface(
            entry: route.entry, viewModel: viewModel, isSignedIn: true,
            turnstileSiteKey: nil, showSignIn: {}, onNavigate: { _ in }
        )

        let row = try surface.environment(\.locale, uiEnglishTestLocale).inspect()
            .find(viewWithAccessibilityIdentifier: "public-profile-post-row")

        XCTAssertNoThrow(try row.find(text: "By testuser"))
    }

    private func strings(in view: some View) throws -> [String] {
        try view.environment(\.locale, uiEnglishTestLocale).inspect()
            .findAll(ViewType.Text.self)
            .compactMap { try? $0.string() }
    }

    private func post(
        username: String? = nil, displayName: String? = nil,
        isAnonymous: Bool = false, deletedAt: Date? = nil
    ) throws -> Post {
        let data = try JSONSerialization.data(withJSONObject: [
            "id": "user-9",
            "username": username as Any? ?? NSNull(),
            "display_account": displayName.map { ["name": $0] } as Any? ?? NSNull()
        ])
        return try Post(
            id: "post", slug: "post", postType: .discussion, title: "Discussion", markdown: nil,
            html: nil, parentId: nil, rootId: nil, createdById: "user-9",
            createdAt: Date(timeIntervalSince1970: 0), broadcast: nil, privacy: .public,
            isAnonymous: isAnonymous, communityId: nil, clearanceStatus: nil, election: nil,
            createdBy: JSONDecoder.vouchaFixtureDecoder.decode(PublicUser.self, from: data),
            deletedAt: deletedAt
        )
    }

    /// One shared post with a named author, and one anonymous post that still carries its author.
    private func feedPage() throws -> Data {
        var posts: [String: Any] = [:]
        for (id, username, isAnonymous) in [("named", "testuser", false), ("anonymous", "hidden-author", true)] {
            var post: [String: Any] = [
                "id": id, "post_type": "discussion", "title": id, "created_by_id": "id-\(id)",
                "created_at": "2024-01-01T00:00:00Z", "privacy": "public", "is_anonymous": isAnonymous,
                "created_by": ["id": "id-\(id)", "username": username]
            ]
            for key in [
                "slug", "markdown", "html", "parent_post_id", "root_post_id", "broadcast", "community_id",
                "clearance_status", "deleted_at", "deleted_by_id", "locked_at", "locked_by_id", "archived_at",
                "archived_by_id", "clearance_reason", "clearance_updated_at", "updated_by_id"
            ] {
                post[key] = NSNull()
            }
            posts[id] = post
        }
        return try JSONSerialization.data(withJSONObject: [
            "results": [["entity_id": "named", "shared_by_id": "sharer"], ["entity_id": "anonymous"]],
            "page_info": ["has_next_page": false, "end_cursor": NSNull()],
            "posts": posts,
            "users": ["sharer": ["id": "sharer", "username": "sharer"]],
            "posts_metrics": [:],
            "post_elections": [:]
        ] as [String: Any])
    }
}
