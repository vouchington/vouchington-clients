import Foundation
import ViewInspector
@testable import VouchaFeatures
import VouchaModels
import XCTest

@MainActor
final class BlueskyPostShareTests: XCTestCase {
    func testComposerOpensWithOnlyTheTitleAndPublicPermalink() throws {
        let sut = try share()
        let url = try sut.inspect().find(ViewType.Link.self).url()
        let parts = try XCTUnwrap(URLComponents(url: url, resolvingAgainstBaseURL: false))
        XCTAssertEqual(parts.host, "bsky.app")
        XCTAssertEqual(parts.path, "/intent/compose")
        XCTAssertEqual(parts.queryItems, [
            URLQueryItem(name: "text", value: "C++ & tea\n\nhttps://example.org/discussion/test")
        ])
        XCTAssertTrue(url.absoluteString.contains("%2B%2B"))
    }

    func testLongTitlePreservesWholeCharactersAndLink() throws {
        let flag = "🇵🇹"
        let url = try XCTUnwrap(share(title: String(repeating: flag, count: 400)).destination)
        let text = try XCTUnwrap(URLComponents(url: url, resolvingAgainstBaseURL: false)?.queryItems?.first?.value)
        XCTAssertEqual(text.count, 300)
        XCTAssertTrue(text.hasSuffix(flag + "…\n\nhttps://example.org/discussion/test"))
    }

    func testRestrictedPostsNeverOfferAnExternalComposer() throws {
        for view in try [
            share(isSignedIn: false), share(enabled: false), share(underReview: true), share(scope: .users),
            share(scope: .followers),
            share(deleted: true), share(privacy: .private), share(clearance: .pending), share(clearance: nil),
            share(type: .comment)
        ] {
            XCTAssertNil(view.destination)
            XCTAssertThrowsError(try view.inspect().find(ViewType.Link.self))
        }
    }

    private func share(
        title: String = "C++ & tea", enabled: Bool = true, isSignedIn: Bool = true,
        underReview: Bool = false,
        scope: BroadcastScope = .everyone, privacy: PostPrivacy = .public,
        deleted: Bool = false, clearance: ClearanceStatus? = .approved, type: PostType = .discussion
    ) throws -> BlueskyPostShare {
        let post = Post(
            id: "post-1", slug: "test", postType: type, title: title, declaredLanguage: "en",
            markdown: nil, html: nil, parentId: nil, rootId: nil, createdById: "user-1",
            createdAt: Date(timeIntervalSince1970: 10), broadcast: scope, privacy: privacy,
            isAnonymous: false, communityId: nil, clearanceStatus: clearance,
            deletedAt: deleted ? Date(timeIntervalSince1970: 20) : nil
        )
        return try BlueskyPostShare(
            post: post, baseURL: XCTUnwrap(URL(string: "https://example.org?hidden=1")),
            enabled: enabled, isSignedIn: isSignedIn, underReview: underReview
        )
    }
}
