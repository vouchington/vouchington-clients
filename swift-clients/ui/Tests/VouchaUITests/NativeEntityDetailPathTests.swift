import Foundation
@testable import VouchaFeatures
import VouchaModels
import VouchaTestSupport
import XCTest

@MainActor
final class NativeEntityDetailPathTests: XCTestCase {
    func testBookmarkTopicsUseCanonicalSpecialOrdinaryEscapedAndFallbackPaths() throws {
        let route = try XCTUnwrap(NativeRouteCatalog.matchingRoute(for: "/my/topics/muted"))
        let viewModel = NativeRouteSurfaceViewModel(
            entry: route.entry,
            client: nil,
            routeMatch: route.match
        )
        let cases: [(String, String?, String)] = [
            ("topic", "topic slug", "/topic/topic%20slug"),
            ("rss_feed", "source/slug", "/source/source%2Fslug"),
            ("fediverse_instance", "instance slug", "/instance/instance%20slug"),
            ("rewards_program", "rewards", "/rewards-program/rewards"),
            ("topic", nil, "/topic/topic-1")
        ]

        for (topicType, slug, expected) in cases {
            let entity = genericTopic(id: "topic-1", slug: slug, topicType: topicType)
            XCTAssertEqual(viewModel.genericBookmarkPath(entity, entityType: "topic"), expected)
        }
    }

    func testProfileTopicsUseCanonicalSpecialOrdinaryEscapedPaths() throws {
        let cases: [(String, String, String)] = [
            ("topic", "topic slug", "/topic/topic%20slug"),
            ("rss_feed", "source/slug", "/source/source%2Fslug"),
            ("fediverse_instance", "instance slug", "/instance/instance%20slug"),
            ("referral_program", "program", "/referral-program/program")
        ]

        for (topicType, slug, expected) in cases {
            let data = try JSONSerialization.data(withJSONObject: [
                "id": "topic-1", "name": "Topic", "slug": slug, "topic_type": topicType,
                "hostname_id": NSNull(), "hostname": NSNull(), "logo_image_id": NSNull(),
                "hero_image_id": NSNull(), "homepage_url_id": NSNull(), "lingua_rs_detected_language": NSNull(),
                "referral_program_id": NSNull(), "referral_program_slug": NSNull(), "rewards_program_id": NSNull()
            ])
            let topic = try JSONDecoder.vouchaFixtureDecoder.decode(Topic.self, from: data)
            XCTAssertEqual(NativeUserProfileNavigationTarget.topic(topic), expected)
        }
        XCTAssertEqual(
            NativeEntityDetailPath.topic(id: "topic-1", slug: nil, topicType: "topic"),
            "/topic/topic-1"
        )
    }

    func testProfileSourcesUseTopicSlugThenTopicIdThenFeedId() throws {
        let cases: [(String?, String?, String)] = [
            ("topic slug", "topic-id", "/source/topic%20slug"),
            (nil, "topic/id", "/source/topic%2Fid"),
            (nil, nil, "/source/feed%20id")
        ]

        for (slug, topicId, expected) in cases {
            var sourceFields: [String: Any] = [
                "id": "feed id", "title": "Source", "feed_type": "article",
                "rss_feed_url": ["url": "https://example.test/feed"],
                "etag": NSNull(), "home_page_url": NSNull(), "last_modified_at": NSNull(),
                "hostname": NSNull(), "publisher_type": NSNull(), "podcast_show": NSNull()
            ]
            if let topicId {
                var fields = ["id": topicId, "name": "Topic", "topic_type": "rss_feed"]
                fields["slug"] = slug
                sourceFields["topic"] = fields
            }
            let source = try JSONDecoder.vouchaFixtureDecoder.decode(
                RssFeedSource.self, from: JSONSerialization.data(withJSONObject: sourceFields)
            )
            XCTAssertEqual(NativeUserProfileNavigationTarget.source(source), expected)
        }
    }

    private func genericTopic(id: String, slug: String?, topicType: String) -> NativeGenericEntity {
        NativeGenericEntity(
            id: id,
            slug: slug,
            name: nil,
            title: nil,
            username: nil,
            subject: nil,
            status: nil,
            postType: nil,
            topicType: topicType,
            feedType: nil,
            pathname: nil,
            hostname: nil,
            url: nil,
            description: nil,
            summary: nil
        )
    }
}
