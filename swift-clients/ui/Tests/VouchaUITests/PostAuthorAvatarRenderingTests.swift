import Foundation
import SwiftUI
import ViewInspector
import VouchaAPI
import VouchaCore
import VouchaDesignSystem
@testable import VouchaFeatures
import VouchaModels
import XCTest

@MainActor
final class PostAuthorAvatarRenderingTests: XCTestCase {
    private let expectedURL =
        "https://images.voucha.ai/images/placements/00000000-0000-7000-8000-000000000301/2/00000000-0000-7000-8000-000000000201?w=48"

    func testRootAncestorAndCommentRenderTheClaimedAuthorPlacement() throws {
        let decoder = fixtureDecoder()
        let root = try decoder.decode(
            PostEnvelope.self,
            from: ApiFixtureLoader.data("native.comments.post-detail.default")
        ).post
        let descendants = try decoder.decode(
            PostThreadEnvelope.self,
            from: ApiFixtureLoader.data("native.comments.descendants.default")
        )
        let ancestors = try decoder.decode(
            PostThreadEnvelope.self,
            from: ApiFixtureLoader.data("native.comments.ancestors.permalink")
        )
        let rootView = section(for: root, isRoot: true, title: root.title ?? "")
            .environment(\.locale, Locale(identifier: "en"))
        let ancestor = try XCTUnwrap(ancestors.posts[CommentFixture.a])
        let ancestorView = section(for: ancestor, isRoot: false, title: ancestor.createdBy?.username ?? "")
            .environment(\.locale, Locale(identifier: "en"))
        let comment = try XCTUnwrap(descendants.posts[CommentFixture.a])
        let commentView = nodeView(for: comment).environment(\.locale, Locale(identifier: "en"))

        try assertPlacement(in: rootView)
        try assertPlacement(in: ancestorView)
        try assertPlacement(in: commentView)
    }

    func testRepeatedCommentWithoutPlacementRevokesRenderedAvatar() throws {
        let data = ApiFixtureLoader.data("native.comments.descendants.default")
        let model = NativeCommentThreadViewModel(client: nil, rootPostId: CommentFixture.root)
        let initial = try fixtureDecoder().decode(PostThreadEnvelope.self, from: data)
        let first = try XCTUnwrap(model.descendantPagination.beginNextPage())
        model.apply(descendantsResponse: initial, request: first)
        let original = try XCTUnwrap(model.descendantPosts.first { $0.id == CommentFixture.a })
        try assertPlacement(in: nodeView(for: original))

        var object = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
        var posts = try XCTUnwrap(object["posts"] as? [String: [String: Any]])
        var author = try XCTUnwrap(posts[CommentFixture.a]?["created_by"] as? [String: Any])
        author.removeValue(forKey: "profile_image_placement")
        posts[CommentFixture.a]?["created_by"] = author
        object["posts"] = posts
        let next = try fixtureDecoder().decode(
            PostThreadEnvelope.self, from: JSONSerialization.data(withJSONObject: object)
        )
        model.descendantPagination.restoreContinuation(endCursor: "next", hasMore: true)
        let continuation = try XCTUnwrap(model.descendantPagination.beginNextPage())
        model.apply(descendantsResponse: next, request: continuation)

        let updated = try XCTUnwrap(model.descendantPosts.first { $0.id == CommentFixture.a })
        XCTAssertEqual(updated.createdBy?.username, original.createdBy?.username)
        XCTAssertTrue(try nodeView(for: updated).inspect().findAll(ViewType.View<AsyncImageView>.self).isEmpty)
    }

    func testAnonymousAndDeletedCommentAuthorsNeverRenderPlacementImages() throws {
        var object = try XCTUnwrap(JSONSerialization.jsonObject(
            with: ApiFixtureLoader.data("native.comments.descendants.default")
        ) as? [String: Any])
        var posts = try XCTUnwrap(object["posts"] as? [String: [String: Any]])
        posts[CommentFixture.b]?["placeholder_state"] = "deleted"
        posts[CommentFixture.b]?["deleted_at"] = "2026-01-02T00:00:00Z"
        object["posts"] = posts
        let response = try fixtureDecoder().decode(
            PostThreadEnvelope.self,
            from: JSONSerialization.data(withJSONObject: object)
        )
        let anonymous = try XCTUnwrap(response.posts[CommentFixture.c])
        let deleted = try XCTUnwrap(response.posts[CommentFixture.b])

        for post in [anonymous, deleted] {
            let rendered = try nodeView(for: post)
                .environment(\.locale, Locale(identifier: "en"))
                .inspect()
            XCTAssertTrue(rendered.findAll(ViewType.View<AsyncImageView>.self).isEmpty)
        }
    }

    func testRootBylineShowsNoAccountIdWhenTheAuthorHasNoName() throws {
        let author = try fixtureDecoder().decode(
            PublicUser.self,
            from: Data(
                """
                {"id":"author-id","profile_image_placement":{"image_id":"00000000-0000-7000-8000-000000000201","placement_id":"00000000-0000-7000-8000-000000000301","placement_revision":2}}
                """.utf8
            )
        )
        let post = Post(
            id: "post-without-username",
            slug: nil,
            postType: .discussion,
            title: "Root post",
            markdown: nil,
            html: nil,
            parentId: nil,
            rootId: "post-without-username",
            createdById: "author-id",
            createdAt: Date(),
            broadcast: .everyone,
            privacy: .public,
            isAnonymous: false,
            communityId: nil,
            clearanceStatus: nil,
            createdBy: author
        )

        let rendered = try section(for: post, isRoot: true, title: "Root post")
            .environment(\.locale, Locale(identifier: "en"))
            .inspect()

        XCTAssertNoThrow(try rendered.find(text: "Deleted user"))
        XCTAssertThrowsError(try rendered.find(text: "author-id"))
        XCTAssertEqual(
            try rendered.find(ViewType.View<AsyncImageView>.self).actualView().resolvedURLString,
            expectedURL
        )
    }

    func testThreadUsesActiveClientImageHostAndHidesDecorativeAvatarFromAccessibility() throws {
        let decoder = fixtureDecoder()
        let root = try decoder.decode(
            PostEnvelope.self,
            from: ApiFixtureLoader.data("native.comments.post-detail.default")
        ).post
        let descendants = try decoder.decode(
            PostThreadEnvelope.self,
            from: ApiFixtureLoader.data("native.comments.descendants.default")
        )
        let ancestors = try decoder.decode(
            PostThreadEnvelope.self,
            from: ApiFixtureLoader.data("native.comments.ancestors.permalink")
        )
        let imageHost = try XCTUnwrap(URL(string: "https://images.self-hosted.example"))
        let config = try AppConfig(
            baseURL: XCTUnwrap(URL(string: "https://api.self-hosted.example")),
            imageBaseURL: imageHost
        )
        let client = APIClient(config: config, protocolClasses: [])
        let surface = NativeCommentThreadSurface(
            client: client,
            routeMatch: nil,
            isSignedIn: false,
            showSignIn: {}
        )
        surface.viewModel.rootPost = root
        surface.viewModel.ancestorPosts = try [XCTUnwrap(ancestors.posts[CommentFixture.a])]
        surface.viewModel.commentTree = try [
            NativeCommentThreadNode(post: XCTUnwrap(descendants.posts[CommentFixture.a]))
        ]

        let images = try surface.inspect().findAll(ViewType.View<AsyncImageView>.self)
        XCTAssertEqual(images.count, 3)
        for image in images {
            XCTAssertTrue(try image.accessibilityHidden())
            XCTAssertTrue(try XCTUnwrap(image.actualView().resolvedURLString).hasPrefix(imageHost.absoluteString))
        }
    }

    private func fixtureDecoder() -> JSONDecoder {
        let decoder = JSONDecoder()
        decoder.keyDecodingStrategy = .convertFromSnakeCase
        decoder.dateDecodingStrategy = .iso8601
        return decoder
    }

    private func assertPlacement(in view: some View, file: StaticString = #filePath, line: UInt = #line) throws {
        let image = try view.inspect().find(ViewType.View<AsyncImageView>.self)
        XCTAssertEqual(try image.actualView().resolvedURLString, expectedURL, file: file, line: line)
    }

    private func section(
        for post: Post,
        isRoot: Bool,
        title: String,
        imageConfig: AppConfig = .shared
    ) -> CommentThreadPostSection {
        CommentThreadPostSection(
            title: .verbatim(title),
            post: post,
            imageConfig: imageConfig,
            embed: nil,
            pathText: "/discussion/root/comment/\(post.id)",
            voteChoice: nil,
            isSignedIn: false,
            canCreateVote: false,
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

    private func nodeView(for post: Post) -> NativeCommentThreadNodeView {
        NativeCommentThreadNodeView(
            node: NativeCommentThreadNode(post: post),
            rootPostId: CommentFixture.root,
            rootPostType: "discussion",
            depth: 0,
            collapsedIds: [],
            isSignedIn: false,
            canCreateVote: false,
            showSignIn: {},
            currentUserId: nil,
            hideDownCount: false,
            inFlightVotePostIds: [],
            bookmarksByPostId: [:],
            postEmbedsByPostId: [:],
            voteChoiceByPostId: [:],
            onToggleCollapse: { _ in },
            onVote: { _, _ in },
            onReply: { _ in },
            onQuote: { _ in },
            onSave: { _ in },
            onReport: { _ in },
            onEdit: { _ in },
            onDelete: { _ in },
            onLock: { _ in }
        )
    }
}
