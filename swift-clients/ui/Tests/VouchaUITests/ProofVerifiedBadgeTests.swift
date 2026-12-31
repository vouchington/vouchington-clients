import Foundation
import SwiftUI
import ViewInspector
@testable import VouchaAPI
import VouchaDesignSystem
@testable import VouchaFeatures
import VouchaLocalization
import VouchaModels
import XCTest

@MainActor
final class ProofVerifiedBadgeTests: NativeRouteSurfaceViewModelTestCase {
    func testPostCardsAndHydratedThreadOnlyShowAnExplicitlyVerifiedProof() throws {
        for (fixture, verified) in [
            ("native.posts.review-linked-experiences", true),
            ("native.posts.review-editable-experiences", false),
            ("native.posts.hacker-news.detail", nil)
        ] {
            let data = ApiFixtureLoader.data(fixture)
            let detail = try JSONDecoder.vouchaFixtureDecoder.decode(PostEnvelope.self, from: data)
            XCTAssertEqual(detail.post.proofVerified, verified)
            let post = detail.post.withRenderedHtml(detail.html)
            for variant in [CardVariant.compact, .expanded] {
                try check(PostCard(post: post, variant: variant), visible: verified == true)
            }
            let section = CommentThreadPostSection(
                title: .verbatim("Post"), post: post, embed: nil,
                pathText: "/review/post", voteChoice: nil, isSignedIn: false,
                canCreateVote: false, showSignIn: {}, hideDownCount: false,
                isRoot: true, isCollapsed: false, onToggleCollapse: {}, onVote: { _ in },
                onReply: {}, onQuote: {}, onSave: {}, onReport: nil, onEdit: nil,
                onDelete: nil, onLock: nil, isSaved: false
            )
            try check(section, visible: verified == true)
            let summary = try JSONDecoder.vouchaFixtureDecoder.decode(NativePostDetailResponse.self, from: data)
            XCTAssertEqual(summary.post.showsProofBadge, verified == true)
        }
    }

    func testReplacingOnlyTheProofStateUpdatesTheReviewsFeed() async throws {
        let route = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/reviews"))
        let model = try NativeRouteSurfaceViewModel(entry: route.entry, client: makeClient(), routeMatch: route.match)
        let fixture = ApiFixtureLoader.data("native.posts.review-linked-experiences")
        let detail = try XCTUnwrap(JSONSerialization.jsonObject(with: fixture) as? [String: Any])
        var post = try XCTUnwrap(detail["post"] as? [String: Any])
        let id = try XCTUnwrap(post["id"] as? String)
        var rows: [NativeRouteDestinationRow] = []
        for verified in [true, false] {
            post["proof_verified"] = verified
            let page: [String: Any] = ["results": [["id": id]], "posts": [id: post]]
            CannedFeedURLProtocol.handlers["/api/v1/posts"] = try (JSONSerialization.data(withJSONObject: page), 200)
            let feed = try await model.loadPostPage(client: makeClient(), after: nil)
            let row = try XCTUnwrap(feed.rows.first?.row)
            rows.append(row)
            try check(NativeSurfaceRow(row: row), visible: verified)
        }
        XCTAssertNotEqual(rows.first, rows.last)
    }

    private func check(_ view: some View, visible: Bool) throws {
        let label = UiMessages.string(.sharedProofVerified, locale: Locale(identifier: "fr"))
        let labels = try view.environment(\.locale, Locale(identifier: "fr")).inspect()
            .findAll(ViewType.Text.self) { try $0.string() == label }
        XCTAssertEqual(labels.count, visible ? 1 : 0)
    }
}
