import Foundation
import SwiftUI
import ViewInspector
import VouchaDesignSystem
@testable import VouchaFeatures
import VouchaLocalization
import VouchaModels
import XCTest

@MainActor
final class SavedLabelsPresentationTests: NativeRouteSurfaceViewModelTestCase {
    func testFollowingFeedResolvesListAttributionArticleAndReadBookmarkFromOrderedReferences() throws {
        let response = try decoder().decode(
            FollowedListFeedResponse.self, from: ApiFixtureLoader.data("native.followed-list-feed.default")
        )
        let id = try XCTUnwrap(response.results.first?.id)
        let entry = try XCTUnwrap(response.listItems[id])
        XCTAssertEqual(entry.listName, "Reading")
        XCTAssertEqual(entry.listId, "list-1")
        XCTAssertEqual(response.rssFeedItems[entry.entityId]?.data?.title, "Saved article")
        XCTAssertEqual(response.bookmarks?[entry.entityId]?["read"], true)
        XCTAssertFalse(response.pageInfo.hasNextPage)
    }

    func testRejectedAuthorCardPreservesReasonAndLanguagesAndOmitsDeletedBody() throws {
        var page = try XCTUnwrap(JSONSerialization.jsonObject(
            with: ApiFixtureLoader.data("native.list-items.default")
        ) as? [String: Any])
        var posts = try XCTUnwrap(page["posts"] as? [String: [String: Any]])
        posts["post-1"]?["clearance_status"] = "rejected"
        posts["post-1"]?["clearance_reason"] = "Review reason"
        posts["post-1"]?["declared_language"] = "fr"
        posts["post-1"]?["lingua_rs_detected_language"] = "it"
        func source() throws -> ReadingCard? {
            page["posts"] = posts
            let response = try decoder().decode(
                ListItemsResponse.self, from: JSONSerialization.data(withJSONObject: page)
            )
            return response.listItems["list-item-2"]?.card
        }
        let row = try ReadingCardView(
            card: XCTUnwrap(source()), mode: .inline, client: makeClient(), viewerId: "user-1",
            hideDownCount: true, isStaffViewer: false
        )
        let post = try row.inspect().find(PostCard.self).actualView().post
        XCTAssertEqual(post.contentPresentation(viewerId: "user-1"), .removedForAuthor)
        XCTAssertEqual(post.clearanceReason, "Review reason")
        XCTAssertEqual(post.declaredLanguage, "fr")
        XCTAssertEqual(post.linguaRsDetectedLanguage, "it")
        posts["post-1"]?["deleted_at"] = "2026-05-12T10:00:00Z"
        XCTAssertNil(try source())
    }

    func testListReaderRendersCardsAndOnlyShowsTheFullArticleInline() throws {
        let client = try makeClient()
        let response = try decoder().decode(
            ListItemsResponse.self, from: ApiFixtureLoader.data("native.list-items.default")
        )
        let article = try XCTUnwrap(response.listItems["list-item-1"]?.card)
        let post = try XCTUnwrap(response.listItems["list-item-2"]?.card)
        for mode in ReadingCardMode.allCases {
            let row = ReadingCardView(
                card: article, mode: mode, client: client, viewerId: nil, hideDownCount: false, isStaffViewer: false
            )
            let card = try row.inspect().find(RssFeedItemCard.self).actualView()
            XCTAssertEqual(card.item.id, "item-1")
            XCTAssertEqual(card.variant, mode == .compact ? .compact : .expanded)
            XCTAssertEqual(card.showsDescription, mode != .inline)
            if mode == .inline {
                let column = try row.inspect().vStack()
                XCTAssertNoThrow(try column.view(RssFeedItemCard.self, 1))
                XCTAssertNoThrow(try column.view(NativeHtmlContent.self, 2))
            } else {
                XCTAssertThrowsError(try row.inspect().find(NativeHtmlContent.self))
            }
            let rendered = ReadingCardView(
                card: post, mode: mode, client: client, viewerId: nil, hideDownCount: false, isStaffViewer: false
            )
            let postCard = try rendered.inspect().find(PostCard.self).actualView()
            XCTAssertEqual(postCard.post.id, "post-1")
            XCTAssertFalse(postCard.canCreateVote)
            XCTAssertFalse(postCard.hideDownCount)
            XCTAssertFalse(postCard.isStaffViewer)
        }
    }

    func testListKeepsContinuationPastHiddenItemsAndUsesArticleFallbackTitle() async throws {
        let path = "/api/v1/lists/list-1/items"
        var page = try XCTUnwrap(JSONSerialization.jsonObject(
            with: ApiFixtureLoader.data("native.list-items.default")
        ) as? [String: Any])
        page["bookmarks"] = ["item-1": ["hide": true], "post-1": ["hide": true]]
        page["page_info"] = ["has_next_page": true, "end_cursor": "continue"]
        CannedFeedURLProtocol.handlers[path] = try (JSONSerialization.data(withJSONObject: page), 200)
        let model = try ListsViewModel(client: makeClient(), publicListId: "list-1")
        await model.loadItems()
        XCTAssertTrue(model.items.isEmpty)
        let view = SelectedListItems(viewModel: model, isStaffViewer: false)
        XCTAssertThrowsError(try view.inspect().find(ReadingCardPicker.self))
        XCTAssertNoThrow(try view.inspect().find(button: "Load more"))

        page["page_info"] = ["has_next_page": false]
        page["bookmarks"] = ["post-1": ["hide": true]]
        var articles = try XCTUnwrap(page["rss_feed_items"] as? [String: [String: Any]])
        articles["item-1"]?["data"] = ["description": "Article without a title"]
        page["rss_feed_items"] = articles
        CannedFeedURLProtocol.handlers[path] = try (JSONSerialization.data(withJSONObject: page), 200)
        await model.loadMoreItems()
        XCTAssertEqual(model.items.map(\.id), ["list-item-1"])
        XCTAssertNoThrow(try view.inspect().find(text: "Saved article"))
    }

    func testSavedListRowsRenderFixtureLabelAndLocalizedUntitledPost() throws {
        let response = try decoder().decode(
            ListItemsResponse.self, from: ApiFixtureLoader.data("native.list-items.default")
        )
        let article = try ListsItemRow(item: XCTUnwrap(response.listItems["list-item-1"]))
        XCTAssertNoThrow(try article.inspect().find(text: "Saved article"))
        XCTAssertThrowsError(try article.inspect().find(text: "item-1"))
        let post = try ListsItemRow(item: XCTUnwrap(response.listItems["list-item-2"]))
        XCTAssertNoThrow(try post.inspect().find(text: "Untitled post"))
        XCTAssertThrowsError(try post.inspect().find(text: "post-1"))
        let french = post.environment(\.locale, Locale(identifier: "fr"))
        XCTAssertNoThrow(try french.inspect().find(text: UiMessages.string(
            .nativeSwiftModerationReportsReviewQueueUntitledPost, locale: Locale(identifier: "fr")
        )))
    }

    func testApplicantRowsJoinNonmemberProfilesAndOfferPerRowReviewWithoutIdInput() async throws {
        let fixture = ApiFixtureLoader.data("web.communities.applications.default")
        let client = try makeClient()
        let viewModel = CommunityDetailViewModel(
            client: client, slug: "builders", initialTab: .applications, isAdministrator: true
        )
        CannedFeedURLProtocol.handlers["/api/v1/communities/builders/applications"] = (fixture, 200)
        let page = try await viewModel.loadApplicationRows(client: client, after: nil)
        XCTAssertEqual(page.items.first?.row.title, "Application testuser")
        XCTAssertEqual(page.items.first?.id, "application-1")
        viewModel.rowPagination.reset(items: page.items)
        let summary = try XCTUnwrap(viewModel.applicationSummaries["application-1"])
        let card = CommunityApplicationSummaryCard(viewModel: viewModel, application: summary)
        XCTAssertNoThrow(try card.inspect().find(text: "testuser"))
        XCTAssertThrowsError(try card.inspect().find(ViewType.Picker.self))
        XCTAssertEqual(try card.inspect().findAll(ViewType.TextField.self).count, 1)
        XCTAssertEqual(try card.inspect().find(ViewType.TextField.self).labelView().text().string(), "Rejection reason")
        XCTAssertFalse(try card.inspect().find(button: "Approve").isDisabled())
        XCTAssertFalse(try card.inspect().find(button: "Reject").isDisabled())
        viewModel.rowPagination.reset()
        XCTAssertTrue(try card.inspect().find(button: "Approve").isDisabled())
        XCTAssertNoThrow(try NativeSurfaceRow(row: XCTUnwrap(page.items.first?.row))
            .inspect().find(text: "Application testuser"))
    }

    func testApplicantDisplayNamePrecedesUsernameAndMissingProfileIsLocalized() async throws {
        let fixture = ApiFixtureLoader.data("web.communities.applications.default")
        var object = try XCTUnwrap(JSONSerialization.jsonObject(with: fixture) as? [String: Any])
        let client = try makeClient()
        let viewModel = CommunityDetailViewModel(
            client: client,
            slug: "builders",
            initialTab: .applications,
            isAdministrator: true
        )
        for (profile, expected) in [
            (["id": "user-1", "name": "Applicant Name", "username": "testuser"], "Applicant Name"),
            (["id": "user-1", "name": " ", "username": "testuser"], "testuser"),
            (["id": "user-1"], "Deleted user")
        ] {
            object["users"] = ["user-1": profile]
            CannedFeedURLProtocol.handlers["/api/v1/communities/builders/applications"] = try (
                JSONSerialization.data(withJSONObject: object), 200
            )
            let page = try await viewModel.loadApplicationRows(client: client, after: nil)
            XCTAssertEqual(page.items.first?.row.title, "Application \(expected)")
            let summary = try XCTUnwrap(viewModel.applicationSummaries["application-1"])
            XCTAssertNoThrow(try CommunityApplicationSummaryCard(viewModel: viewModel, application: summary)
                .inspect().find(text: expected))
        }
        object["users"] = [:] as [String: Any]
        CannedFeedURLProtocol.handlers["/api/v1/communities/builders/applications"] = try (
            JSONSerialization.data(withJSONObject: object), 200
        )
        let page = try await viewModel.loadApplicationRows(client: client, after: nil)
        let row = try XCTUnwrap(page.items.first?.row)
        XCTAssertEqual(row.title, "Application Deleted user")
        XCTAssertNoThrow(try NativeSurfaceRow(row: row).environment(\.locale, Locale(identifier: "fr"))
            .inspect().find(text: UiMessages.string(
                .message(
                    .nativeSwiftCommunitiesApplicationValue,
                    textParameters: ["id": .message(.nativeSwiftDynamicConfigFeatureFlagsDeletedUser)]
                ),
                locale: Locale(identifier: "fr")
            )))
    }

    private func decoder() -> JSONDecoder {
        let decoder = JSONDecoder()
        decoder.keyDecodingStrategy = .convertFromSnakeCase
        decoder.dateDecodingStrategy = .iso8601
        return decoder
    }
}
