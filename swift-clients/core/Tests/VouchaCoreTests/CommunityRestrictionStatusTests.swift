import VouchaAPI
import VouchaModels
import XCTest

final class CommunityRestrictionStatusTests: XCTestCase {
    func testEveryPageCarriesItsStatusAndOpaqueCursor() {
        for status in CommunityRestrictionStatus.allCases {
            let endpoint = Endpoint.communityRestrictions(
                idOrSlug: "test-community", after: "opaque", status: status
            )
            XCTAssertEqual(endpoint.queryItems, [
                URLQueryItem(name: "status", value: status.rawValue),
                URLQueryItem(name: "after", value: "opaque")
            ])
        }
    }

    func testActiveRowsStayActiveInServerOrder() throws {
        let response = try response("web.communities.restrictions.active")

        XCTAssertEqual(
            response.results.map(\.id),
            ["00000000-0000-7000-8000-000000000702", "00000000-0000-7000-8000-000000000701"]
        )
        XCTAssertEqual(
            response.results.compactMap { response.communityRestrictions[$0.id]?.outcome(in: .active) },
            [.active, .active]
        )
    }

    func testPastRowsAreLiftedOrExpired() throws {
        let response = try response("web.communities.restrictions.past")

        XCTAssertEqual(
            response.results.compactMap { response.communityRestrictions[$0.id]?.outcome(in: .past) },
            [.lifted, .expired]
        )
    }

    private func response(_ fixtureId: String) throws -> CommunityRestrictionsResponse {
        try JSONDecoder.vouchaFixtureDecoder.decode(
            CommunityRestrictionsResponse.self,
            from: ApiFixtureLoader.data(fixtureId)
        )
    }
}
