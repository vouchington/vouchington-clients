import Foundation
#if canImport(FoundationNetworking)
    import FoundationNetworking
#endif
@testable import VouchaAPI
import VouchaCore
import XCTest

final class CommunityLimitErrorTests: XCTestCase {
    func testTransportPreservesBothCodesWithAndWithoutServerMessage() async throws {
        let client = try APIClient(config: AppConfig(baseURL: XCTUnwrap(URL(string: "https://voucha.test"))))
        let response = try XCTUnwrap(HTTPURLResponse(
            url: XCTUnwrap(URL(string: "https://voucha.test")), statusCode: 409, httpVersion: nil, headerFields: nil
        ))
        for (id, code, limit) in [
            (
                "native.communities.membership-cap.join.conflict",
                "COMMUNITY_MEMBERSHIP_LIMIT_REACHED",
                CommunityLimit.membership
            ),
            (
                "native.communities.moderator-cap.promotion.conflict",
                "COMMUNITY_MODERATOR_LIMIT_REACHED",
                CommunityLimit.moderator
            )
        ] {
            for withMessage in [true, false] {
                let data = withMessage ? ApiFixtureLoader.data(id) : try JSONSerialization
                    .data(withJSONObject: ["code": code])
                do {
                    try await client.validate(response: response, data: data)
                    XCTFail("Expected \(code) to throw")
                } catch {
                    guard let error = error as? VouchaError else { return XCTFail("Expected API error") }
                    XCTAssertEqual(error.communityLimit, limit)
                    XCTAssertFalse(error.isRecoverableByTurnstileFallback)
                    switch error {
                    case let .api(status, actualCode):
                        XCTAssertFalse(withMessage)
                        XCTAssertEqual(status, 409)
                        XCTAssertEqual(actualCode, code)
                    case let .apiMessage(status, actualCode, message):
                        XCTAssertTrue(withMessage)
                        XCTAssertEqual(status, 409)
                        XCTAssertEqual(actualCode, code)
                        XCTAssertFalse(message.isEmpty)
                    default: XCTFail("Lost API error code")
                    }
                }
            }
        }
    }

    func testFeedLimitIsScopedToCommunitySourcesAndRequiresNumericLimit() async throws {
        let url = try XCTUnwrap(URL(string: "https://voucha.test"))
        let client = APIClient(config: AppConfig(baseURL: url))
        let response = try XCTUnwrap(HTTPURLResponse(url: url, statusCode: 422, httpVersion: nil, headerFields: nil))
        let endpoint = Endpoint.addCommunityListRssFeed(idOrSlug: "builders", rssFeedId: "feed")
        let body = Data(#"{"code":"community_list_feed_limit_reached","limit":17}"#.utf8)
        do {
            try await client.validate(response: response, data: body, endpointPath: endpoint.path)
            XCTFail("Expected the feed limit")
        } catch let error as CommunityFeedLimitFailure {
            XCTAssertEqual(error.limit, 17)
        }
        let malformed = Data(#"{"code":"community_list_feed_limit_reached","limit":"17"}"#.utf8)
        for (path, payload) in [(endpoint.path, malformed), ("/api/v1/search", body)] {
            do {
                try await client.validate(response: response, data: payload, endpointPath: path)
                XCTFail("Expected an API error")
            } catch let error as VouchaError {
                XCTAssertEqual(error.apiCode, "community_list_feed_limit_reached")
            }
        }
    }

    func testUnknownConflictAndOtherStatusesDoNotMapToCaps() {
        XCTAssertNil(VouchaError.api(statusCode: 409, preconditionCode: "UNKNOWN_CONFLICT").communityLimit)
        XCTAssertNil(VouchaError.apiMessage(statusCode: 409, preconditionCode: nil, message: "Conflict").communityLimit)
        XCTAssertNil(VouchaError.api(statusCode: 403, preconditionCode: "COMMUNITY_MEMBERSHIP_LIMIT_REACHED")
            .communityLimit)
        XCTAssertNil(VouchaError.apiMessage(
            statusCode: 500,
            preconditionCode: "COMMUNITY_MODERATOR_LIMIT_REACHED",
            message: "Failure"
        ).communityLimit)
    }
}
