import Foundation
import VouchaAPI
import VouchaModels
import VouchaTestSupport
import XCTest

final class ModerationIndicatorTests: XCTestCase {
    func testEntityAndDuplicateClustersOnBothPages() throws {
        for (page, count, more) in [("default", 4, true), ("page-2", 3, false)] {
            let response = try JSONDecoder.vouchaFixtureDecoder.decode(
                StaffClusteredModerationReportsResponse.self,
                from: ApiFixtureLoader.data("native.moderation.reports.clustered." + page)
            )
            XCTAssertEqual(response.clusters.count, count)
            XCTAssertEqual(response.pageInfo.hasNextPage, more)
            XCTAssertEqual(response.duplicateClusters.count, 1)
            let duplicate = try XCTUnwrap(response.duplicateClusters.first)
            XCTAssertEqual(duplicate.signal, "content_hash_duplicate")
            XCTAssertEqual(duplicate.clusters.count, 3)
            for cluster in duplicate.clusters {
                XCTAssertTrue(cluster.indicators.contentHashDuplicate)
                XCTAssertFalse(cluster.indicators.embeddingsSimilarity)
            }
        }
    }

    func testCommunityRestrictionsWithoutSuggestion() throws {
        let response = try JSONDecoder.vouchaFixtureDecoder.decode(
            CommunityRestrictionsResponse.self,
            from: ApiFixtureLoader.data("web.communities.restrictions.default")
        )
        XCTAssertTrue(response.results.isEmpty)
        XCTAssertTrue(response.communityRestrictions.isEmpty)
        XCTAssertFalse(response.pageInfo.hasNextPage)
    }
}
