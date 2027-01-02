import Foundation
import ViewInspector
@testable import VouchaAPI
@testable import VouchaFeatures
import XCTest

@MainActor
final class ReaderPageSettingsTests: NativeRouteSurfaceViewModelTestCase {
    private let path = "/api/v1/content-limits"
    private let feed = "/api/v1/feeds/rss_feed_items/any"
    private let empty = Data(
        #"{"results":[],"page_info":{"has_next_page":true,"end_cursor":"next"},"rss_feed_items":{}}"#
            .utf8
    )

    private func configure(cap: Int, compact: Int = 17, inline: Int = 7, omitting: [String] = []) throws {
        let data = ApiFixtureLoader.data("native.content-limits.default")
        var limits = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
        var reader = try XCTUnwrap(limits["reader"] as? [String: Int])
        reader["empty_page_limit"] = cap
        reader["compact_page_size"] = compact
        reader["inline_page_size"] = inline
        for field in omitting {
            reader.removeValue(forKey: field)
        }
        limits["reader"] = reader
        CannedFeedURLProtocol.handlers[path] = try (JSONSerialization.data(withJSONObject: limits), 200)
    }

    private func limits(for path: String) -> [String] {
        CannedFeedURLProtocol.capturedURLs.filter { $0.path == path }.compactMap { url in
            URLComponents(url: url, resolvingAgainstBaseURL: false)?.queryItems?.first { $0.name == "limit" }?.value
        }
    }

    func testReaderBudgetsEmptyResponsesAndUsesCurrentModeOnManualContinuation() async throws {
        try configure(cap: 2)
        CannedFeedURLProtocol.handlers[feed] = (empty, 200)
        let model = try RSSFeedListViewModel(client: makeClient(), contentType: .news)
        await model.load(for: .signedOut)
        XCTAssertEqual(limits(for: feed), ["17", "17"])
        XCTAssertTrue(model.pagination.needsManualContinuation)
        model.inlineMode = true
        await model.loadNextPage()
        XCTAssertEqual(limits(for: feed), ["17", "17", "7", "7"])
        XCTAssertTrue(model.pagination.needsManualContinuation)
    }

    func testMissingReaderFieldsKeepBothValidPageSizes() async throws {
        try configure(cap: 2, omitting: ["empty_page_limit", "read_delay_ms"])
        let limits = try await makeClient().readerPageSettings()
        XCTAssertEqual(limits.emptyPageLimit, 5)
        XCTAssertEqual(limits.pageSize(inline: false), 17)
        XCTAssertEqual(limits.pageSize(inline: true), 7)
    }

    func testInvalidOrMissingLimitsFallBackPerField() async throws {
        try configure(cap: 11, compact: 101)
        let client = try makeClient()
        let limits = await client.readerPageSettings()
        XCTAssertEqual(limits.emptyPageLimit, 5)
        XCTAssertEqual(limits.pageSize(inline: true), 7)
        XCTAssertEqual(limits.pageSize(inline: false), 25)
        CannedFeedURLProtocol.handlers[path] = (Data(), 503)
        let fallback = await client.readerPageSettings()
        XCTAssertEqual(fallback.emptyPageLimit, 5)
        XCTAssertEqual(fallback.pageSize(inline: true), 10)
        XCTAssertEqual(fallback.pageSize(inline: false), 25)
    }

    func testFollowedListsOfferManualContinuationAfterConfiguredLimit() async throws {
        try configure(cap: 1)
        let listPath = "/api/v1/lists/feed"
        let data = ApiFixtureLoader.data("native.followed-list-feed.default")
        var hidden = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
        hidden["bookmarks"] = ["item-1": ["hide": true]]
        hidden["page_info"] = ["has_next_page": true, "end_cursor": "later"]
        CannedFeedURLProtocol.queuedHandlers[listPath] = try [
            (JSONSerialization.data(withJSONObject: hidden), 200, 0), (data, 200, 0)
        ]
        CannedFeedURLProtocol.handlers["/api/v1/my/identity"] = (PrivateUserTestFixture.identityEnvelope(), 200)
        let model = try FollowedListFeed(session: ListFollowSession(client: makeClient(), viewerId: "user-1"))
        await model.reload()
        XCTAssertTrue(model.pages.needsManualContinuation)
        let view = FollowedListFeedRows(feed: model, showList: { _ in }, navigate: { _ in })
        XCTAssertNoThrow(try view.inspect().find(button: "Load more"))
        model.inline = true
        await model.loadMore()
        XCTAssertEqual(limits(for: listPath), ["17", "7"])
        XCTAssertEqual(model.pages.items.count, 1)
    }
}
