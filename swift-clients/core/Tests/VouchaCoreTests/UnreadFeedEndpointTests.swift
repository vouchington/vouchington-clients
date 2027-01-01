import Foundation
import VouchaAPI
import XCTest

final class UnreadFeedEndpointTests: XCTestCase {
    func testGlobalAndPersonalFeedsCombineUnreadWithExistingFilters() {
        for unreadOnly in [false, true] {
            let endpoints = [
                Endpoint.rssFeedItems(after: "cursor", hasHackerNewsReferences: true, unreadOnly: unreadOnly),
                Endpoint.allRssFeedItems(after: "cursor", hasHackerNewsReferences: true, unreadOnly: unreadOnly)
            ]
            for endpoint in endpoints {
                let query = endpoint.queryItems
                XCTAssertEqual(query.first { $0.name == "after" }?.value, "cursor")
                XCTAssertEqual(query.first { $0.name == "has_hacker_news_references" }?.value, "true")
                XCTAssertEqual(query.filter { $0.name == "read" }.compactMap(\.value), unreadOnly ? ["false"] : [])
            }
        }
    }
}
