import Foundation
@testable import VouchaAPI
import XCTest

final class LandingPageEndpointCoverageTests: XCTestCase {
    func testCandidatePaginationForwardsOpaqueParameters() {
        let cursor = "opaque+/= &cursor"
        let endpoint = Endpoint.myLandingPageCandidates(limit: 37, after: cursor)
        XCTAssertEqual(endpoint.queryItems, [
            URLQueryItem(name: "limit", value: "37"),
            URLQueryItem(name: "after", value: cursor)
        ])
        XCTAssertTrue(Endpoint.myLandingPageCandidates().queryItems.isEmpty)
    }

    func testLandingPageEndpointsUseExpectedRoutesAndBodies() {
        assertEndpoint(Endpoint.myLandingPages, path: "/api/v1/my/landing-pages")
        assertEndpoint(Endpoint.myLandingPageCandidates, path: "/api/v1/my/landing-pages/candidates")
        assertEndpoint(Endpoint.myLandingPage(id: "page 1"), path: "/api/v1/my/landing-pages/page%201")
        assertEndpoint(
            Endpoint.createMyLandingPage(title: "My Links", subtitle: .value("Everything"), slug: "my-links"),
            method: .POST,
            path: "/api/v1/my/landing-pages",
            body: [
                "title": "My Links",
                "subtitle": "Everything",
                "slug": "my-links"
            ]
        )
        assertEndpoint(
            Endpoint.createMyLandingPage(title: "My Links", subtitle: .null, slug: "my-links"),
            method: .POST,
            path: "/api/v1/my/landing-pages",
            body: [
                "title": "My Links",
                "subtitle": NSNull(),
                "slug": "my-links"
            ]
        )
        assertEndpoint(
            Endpoint.updateMyLandingPage(
                id: "page 1",
                body: LandingPageMetadataBody(title: "Updated Links", subtitle: .null, slug: "updated-links")
            ),
            method: .PATCH,
            path: "/api/v1/my/landing-pages/page%201",
            body: [
                "title": "Updated Links",
                "subtitle": NSNull(),
                "slug": "updated-links"
            ]
        )
        assertEndpoint(
            Endpoint.setDefaultMyLandingPage(id: "page 1"),
            method: .PATCH,
            path: "/api/v1/my/landing-pages/page%201",
            body: [
                "is_default": true
            ]
        )
        assertEndpoint(
            Endpoint.deleteMyLandingPage(id: "page 1"),
            method: .DELETE,
            path: "/api/v1/my/landing-pages/page%201"
        )
    }

    func testLandingPageReplaceItemsEndpointEncodesEveryItemType() {
        assertEndpoint(
            Endpoint.replaceMyLandingPageItems(
                id: "page 1",
                expectedItemIds: ["item-2", "item-1"],
                items: [
                    .profileLink(id: "profile-link-1"),
                    .review(id: "review-1"),
                    .referralLink(id: "referral-link-1"),
                    .topicGroup(
                        topicId: "topic-1",
                        entries: [
                            .review(id: "review-2"),
                            .referralLink(id: "referral-link-2")
                        ]
                    ),
                    .link(label: "Newsletter", url: "https://example.com/newsletter")
                ]
            ),
            method: .PUT,
            path: "/api/v1/my/landing-pages/page%201/items",
            body: [
                "expected_item_ids": ["item-2", "item-1"],
                "items": [
                    [
                        "type": "profile_link",
                        "profile_link_id": "profile-link-1"
                    ],
                    [
                        "type": "review",
                        "review_post_id": "review-1"
                    ],
                    [
                        "type": "referral_link",
                        "referral_link_id": "referral-link-1"
                    ],
                    [
                        "type": "topic_group",
                        "topic_id": "topic-1",
                        "entries": [
                            [
                                "type": "review",
                                "review_post_id": "review-2"
                            ],
                            [
                                "type": "referral_link",
                                "referral_link_id": "referral-link-2"
                            ]
                        ]
                    ],
                    [
                        "type": "link",
                        "label": "Newsletter",
                        "url": "https://example.com/newsletter"
                    ]
                ]
            ]
        )
    }

    func testProductSurfaceSignalsMatchTheWebRequestShape() throws {
        let page = "00000000-0000-7000-8000-000000000001"
        let item = "00000000-0000-7000-8000-000000000002"
        let member = "00000000-0000-7000-8000-000000000003"
        let events = try [
            XCTUnwrap(ProductEvent(page: .landingPage, id: page)),
            XCTUnwrap(ProductEvent(landingPageId: page, itemId: item)),
            XCTUnwrap(ProductEvent(landingPageId: page, itemId: item, groupMemberId: member)),
            XCTUnwrap(ProductEvent(page: .rssFeed, id: page)),
            XCTUnwrap(ProductEvent(page: .rssFeedItem, id: item))
        ]
        assertEndpoint(Endpoint.productEvents(events), method: .POST, path: "/api/v1/events", body: ["events": [
            ["type": "page_view", "page_kind": "landing_page", "page_id": page],
            ["type": "click", "page_kind": "landing_page", "page_id": page, "target_kind": "item", "target_id": item],
            [
                "type": "click",
                "page_kind": "landing_page",
                "page_id": page,
                "target_kind": "item",
                "target_id": item,
                "group_member_id": member
            ],
            ["type": "page_view", "page_kind": "rss_feed", "page_id": page],
            ["type": "page_view", "page_kind": "rss_feed_item", "page_id": item]
        ]])
        XCTAssertNil(ProductEvent(page: .rssFeedItem, id: "https://unsafe.invalid"))
        XCTAssertNil(ProductEvent(landingPageId: page, itemId: "invalid"))
        XCTAssertNil(ProductEvent(landingPageId: page, itemId: item, groupMemberId: "invalid"))
    }
}
