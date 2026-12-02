import Foundation
import ViewInspector
import VouchaAPI
import VouchaCore
import VouchaDesignSystem
@testable import VouchaFeatures
import VouchaModels
import XCTest

@MainActor
final class CommentThreadPostImagesTests: XCTestCase {
    func testReturnedPlacementRendersWithConfiguredHostAndCaption() throws {
        let post = try fixturePost()
        let image = try XCTUnwrap(post.images?.first)
        XCTAssertEqual(image.placementId, "00000000-0000-7000-8000-000000000803")
        XCTAssertEqual(image.placementRevision, 1)
        XCTAssertEqual(image.imageId, "00000000-0000-7000-8000-000000000802")
        XCTAssertEqual(image.orderIndex, 0)
        XCTAssertEqual(image.caption, "Fixture copyright placement image")
        let view = section(post.withRenderedHtml("<p>Body</p>"))
        let rendered = try view.inspect().find(CommentThreadPostImages.self)
        XCTAssertEqual(
            try rendered.find(ViewType.View<AsyncImageView>.self).actualView().resolvedURLString,
            "https://custom.example/images/placements/00000000-0000-7000-8000-000000000803/1/00000000-0000-7000-8000-000000000802?w=960"
        )
        XCTAssertNoThrow(try rendered.find(text: "Fixture copyright placement image"))
    }

    func testAttachmentsRespectVisibilityAndMissingImages() throws {
        for (changes, root, collapsed, staff, visible) in [
            ([String: Any](), true, false, false, true),
            (["is_anonymous": true], true, false, false, true),
            (["clearance_status": "in_review"], true, false, false, true),
            (["clearance_status": "in_review"], true, false, true, false),
            (["clearance_status": "rejected"], true, false, true, false),
            (["deleted_at": "2026-01-01T00:00:00Z"], true, false, false, false),
            (["placeholder_state": "deleted"], true, false, false, false),
            ([String: Any](), false, false, false, false),
            ([String: Any](), true, true, false, false)
        ] {
            let view = try section(fixturePost(changes: changes), root: root, collapsed: collapsed, staff: staff)
            if visible {
                XCTAssertNoThrow(try view.inspect().find(CommentThreadPostImages.self))
            } else {
                XCTAssertThrowsError(try view.inspect().find(CommentThreadPostImages.self))
            }
        }
        XCTAssertNil(try fixturePost(includeImages: false).images)
        XCTAssertThrowsError(try section(fixturePost(includeImages: false)).inspect()
            .find(CommentThreadPostImages.self))
    }

    func testInvalidPlacementShowsAccessibleTextFallback() throws {
        let view = try section(fixturePost(invalidPlacement: true))
        let images = try view.inspect().find(CommentThreadPostImages.self)
        XCTAssertNoThrow(try images.find(text: "Image"))
        XCTAssertThrowsError(try images.find(ViewType.View<AsyncImageView>.self))
    }

    func testMultipleInvalidPlacementsShowBothCaptions() throws {
        let fixture = try XCTUnwrap(JSONSerialization.jsonObject(with: ApiFixtureLoader.data(
            "native.posts.images.placement.default"
        )) as? [String: Any])
        var first = try XCTUnwrap((fixture["images"] as? [[String: Any]])?.first)
        first["placement_id"] = ""
        first["image_id"] = ""
        first["caption"] = "First caption"
        var second = first
        second["caption"] = "Second caption"
        let view = try section(fixturePost(changes: ["images": [first, second]]))
        let images = try view.inspect().find(CommentThreadPostImages.self)

        let texts = try images.findAll(ViewType.Text.self).map { try $0.string() }
        XCTAssertEqual(texts.filter { $0 == "Image" }.count, 2)
        XCTAssertTrue(texts.contains("First caption"))
        XCTAssertTrue(texts.contains("Second caption"))
    }

    func testPostCardRendersOnlyAuthorizedThumbnailOnActiveHost() throws {
        let config = try AppConfig(
            baseURL: XCTUnwrap(URL(string: "https://api.example")),
            imageBaseURL: XCTUnwrap(URL(string: "https://custom.example"))
        )
        let card = try PostCard(post: fixturePost(), imageConfig: config)
        XCTAssertEqual(
            try card.inspect().find(ViewType.View<AsyncImageView>.self).actualView().resolvedURLString,
            "https://custom.example/images/placements/00000000-0000-7000-8000-000000000803/1/00000000-0000-7000-8000-000000000802?w=160"
        )
        for changes in [
            ["clearance_status": "rejected"],
            ["deleted_at": "2026-01-01T00:00:00Z"],
            ["placeholder_state": "deleted"],
            ["clearance_status": "in_review"]
        ] {
            let hidden = try PostCard(post: fixturePost(changes: changes), imageConfig: config, isStaffViewer: true)
            XCTAssertThrowsError(try hidden.inspect().find(ViewType.View<AsyncImageView>.self))
        }
        let fallback = try PostCard(post: fixturePost(invalidPlacement: true), imageConfig: config)
        XCTAssertNoThrow(try fallback.inspect().find(text: "Image"))
    }

    func testEditAppliesReturnedImageRevisionAndClearsRemovedPlacements() async throws {
        CannedFeedURLProtocol.reset()
        defer { CannedFeedURLProtocol.reset() }
        let initialPost = try fixturePost()
        let client = try APIClient(
            config: AppConfig(baseURL: XCTUnwrap(URL(string: "https://api.example"))),
            cookieStorage: HTTPCookieStorage(),
            protocolClasses: [CannedFeedURLProtocol.self]
        )
        let model = NativeCommentThreadViewModel(
            client: client, rootPostId: initialPost.id, currentUserId: initialPost.createdById
        )
        model.rootPost = initialPost
        let route = "/api/v1/posts/\(initialPost.id)"
        let fixture = try XCTUnwrap(JSONSerialization.jsonObject(with: ApiFixtureLoader.data(
            "native.posts.images.placement.default"
        )) as? [String: Any])
        var updated = try XCTUnwrap(fixture["images"] as? [[String: Any]])
        updated[0]["placement_revision"] = 2
        CannedFeedURLProtocol.handlers[route] = try (
            fixturePostData(changes: ["images": updated, "html": "<p>Edited</p>", "markdown": "Edited"]),
            200
        )

        await model.edit(postId: initialPost.id, markdown: "Edited")

        XCTAssertEqual(model.rootPost?.markdown, "Edited")
        XCTAssertEqual(model.rootPost?.images?.first?.placementRevision, 2)
        CannedFeedURLProtocol.handlers[route] = try (
            fixturePostData(changes: ["images": [], "html": "<p>Second edit</p>", "markdown": "Second edit"]),
            200
        )

        await model.edit(postId: initialPost.id, markdown: "Second edit")

        XCTAssertEqual(model.rootPost?.markdown, "Second edit")
        XCTAssertEqual(model.rootPost?.images?.count, 0)
    }

    private func fixturePost(
        changes: [String: Any] = [:], includeImages: Bool = true, invalidPlacement: Bool = false
    ) throws -> Post {
        try JSONDecoder.vouchaFixtureDecoder.decode(
            PostEnvelope.self,
            from: fixturePostData(changes: changes, includeImages: includeImages, invalidPlacement: invalidPlacement)
        ).post
    }

    private func fixturePostData(
        changes: [String: Any], includeImages: Bool = true, invalidPlacement: Bool = false
    ) throws -> Data {
        var detail = try XCTUnwrap(JSONSerialization.jsonObject(with: ApiFixtureLoader.data(
            "native.comments.post-detail.default"
        )) as? [String: Any])
        var post = try XCTUnwrap(detail["post"] as? [String: Any])
        if includeImages {
            let fixture = try XCTUnwrap(JSONSerialization.jsonObject(with: ApiFixtureLoader.data(
                "native.posts.images.placement.default"
            )) as? [String: Any])
            var images = try XCTUnwrap(fixture["images"] as? [[String: Any]])
            if invalidPlacement { images[0]["placement_id"] = "" }
            post["images"] = images
        }
        for (key, value) in changes {
            post[key] = value
        }
        detail["post"] = post
        return try JSONSerialization.data(withJSONObject: detail)
    }

    private func section(_ post: Post, root: Bool = true, collapsed: Bool = false, staff: Bool = false)
        -> CommentThreadPostSection {
        CommentThreadPostSection(
            title: .verbatim("Post"), post: post,
            imageConfig: AppConfig(
                baseURL: URL(string: "https://api.example")!,
                imageBaseURL: URL(string: "https://custom.example")!
            ),
            embed: nil, pathText: "/post", voteChoice: nil, isSignedIn: false, canCreateVote: false,
            showSignIn: {}, hideDownCount: false, isRoot: root, isCollapsed: collapsed,
            onToggleCollapse: {}, onVote: { _ in }, onReply: {}, onQuote: {}, onSave: {},
            onReport: nil, onEdit: nil, onDelete: nil, onLock: nil, isSaved: false, isStaffViewer: staff
        )
    }
}
