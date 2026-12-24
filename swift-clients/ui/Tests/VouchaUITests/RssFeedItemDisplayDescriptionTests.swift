import Foundation
import ViewInspector
@testable import VouchaDesignSystem
import VouchaModels
import VouchaTestSupport
import XCTest

private struct ProducerList: Decodable {
    let rssFeedItems: [String: RssFeedItem]
}

@MainActor
final class RssFeedItemDisplayDescriptionTests: XCTestCase {
    func testListCardShowsTheProducerDescription() throws {
        let item = try producerListItem()

        let sut = RssFeedItemCard(item: item)

        XCTAssertNoThrow(try sut.inspect().find(text: "A short snippet"))
    }

    func testListCardShowsNoPreviewWithoutADescription() throws {
        let item = try makeItem(description: nil)

        let texts = try RssFeedItemCard(item: item).inspect().findAll(ViewType.Text.self).map { try $0.string() }

        XCTAssertEqual(texts, ["Title"])
    }

    func testPlainTextIsShownAsItIs() throws {
        for text in ["Use Array<T> & the <p> tag when a < b", "First line\nSecond line", "AT&amp;T"] {
            XCTAssertEqual(try makeItem(description: text).displayDescription, text)
        }
    }

    func testFeedHtmlFromAnOlderServerIsReducedToItsWords() throws {
        let html = #"<p>Fish &amp; <a href="https://example.com">chips</a><br>today</p><img src="x.png">"#

        XCTAssertEqual(try makeItem(description: html).displayDescription, "Fish & chips today")
    }

    func testBlankDescriptionsAreAbsent() throws {
        for text in ["", "  \n ", #"<img src="x.png">"#] {
            XCTAssertNil(try makeItem(description: text).displayDescription)
        }
    }

    private func producerListItem() throws -> RssFeedItem {
        let decoder = JSONDecoder()
        decoder.keyDecodingStrategy = .convertFromSnakeCase
        decoder.dateDecodingStrategy = .iso8601
        let response = try decoder.decode(
            ProducerList.self,
            from: ApiFixtureLoader.data("native.rss-feed-items.hacker-news.list")
        )
        return try XCTUnwrap(response.rssFeedItems["item-1"])
    }

    private func makeItem(description: String?) throws -> RssFeedItem {
        var data: [String: Any] = ["title": "Title"]
        data["description"] = description
        let json = try JSONSerialization.data(withJSONObject: ["id": "item-1", "rss_feed_id": "feed-1", "data": data])
        let decoder = JSONDecoder()
        decoder.keyDecodingStrategy = .convertFromSnakeCase
        return try decoder.decode(RssFeedItem.self, from: json)
    }
}
