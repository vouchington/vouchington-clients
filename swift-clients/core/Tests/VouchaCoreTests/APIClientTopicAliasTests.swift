import Foundation
@testable import VouchaAPI
@testable import VouchaCore
@testable import VouchaModels
import XCTest

private let topicID = "70000000-0000-7000-8000-000000005170"
private let travelID = "70000000-0000-7000-8000-000000005173"
private let tripsID = "70000000-0000-7000-8000-000000005174"

final class APIClientTopicAliasTests: XCTestCase {
    private struct EmptyResponse: Decodable {}

    private func makeClient() throws -> APIClient {
        let baseURL = try XCTUnwrap(URL(string: "https://api.test"))
        return APIClient(
            config: AppConfig(baseURL: baseURL, turnstileSiteKey: "test"),
            cookieStorage: IsolatedHTTPCookieStorage.make(),
            protocolClasses: [NativeBrowseProtocol.self]
        )
    }

    func testNativeBrowseSendsOnlyLimitToEachCollection() async throws {
        let client = try makeClient()
        let topics: String = try await client.nativeBrowse(kind: .topics, limit: 7)
        let hostnames: String = try await client.nativeBrowse(kind: .hostnames, limit: 7)
        let urls: String = try await client.nativeBrowse(kind: .urls, limit: 7)
        XCTAssertEqual(topics, "/api/v1/topics")
        XCTAssertEqual(hostnames, "/api/v1/hostnames")
        XCTAssertEqual(urls, "/api/v1/urls")
    }

    func testPagesTopicAliasesAndUnlinksByUUID() async throws {
        let client = try makeClient()
        let first: Page<TopicAlias> = try await client.send(.topicAliases(topicId: topicID))
        XCTAssertEqual(first.results, [TopicAlias(id: travelID, alias: "travel", topicId: topicID)])
        XCTAssertEqual(first.pageInfo, .init(hasNextPage: true, endCursor: "cursor-1", startCursor: "cursor-1"))

        let second: Page<TopicAlias> = try await client.send(
            .topicAliases(topicId: topicID, after: first.pageInfo.endCursor)
        )
        XCTAssertEqual(second.results, [TopicAlias(id: tripsID, alias: "trips", topicId: topicID)])
        XCTAssertEqual(second.pageInfo, .init(hasNextPage: false, endCursor: "cursor-2", startCursor: "cursor-2"))

        let alias = try XCTUnwrap(second.results.first)
        let _: EmptyResponse = try await client.send(.deleteTopicAlias(topicId: topicID, aliasId: alias.id))
    }
}

private final class NativeBrowseProtocol: URLProtocol {
    override class func canInit(with _: URLRequest) -> Bool {
        true
    }

    override class func canonicalRequest(for request: URLRequest) -> URLRequest {
        request
    }

    override func stopLoading() {}

    override func startLoading() {
        let path = "/api/v1/topics/\(topicID)/aliases"
        let body: String
        let status: Int
        switch (request.httpMethod, request.url?.path, request.url?.query) {
        case let ("GET", .some(collection), "limit=7"):
            status = 200
            body = #""\#(collection)""#
        case ("GET", path, nil):
            status = 200
            body = """
            {"results":[{"id":"\(travelID)","alias":"travel","topic_id":"\(topicID)"}],
             "page_info":{"has_next_page":true,"start_cursor":"cursor-1","end_cursor":"cursor-1"}}
            """
        case ("GET", path, "after=cursor-1"):
            status = 200
            body = """
            {"results":[{"id":"\(tripsID)","alias":"trips","topic_id":"\(topicID)"}],
             "page_info":{"has_next_page":false,"start_cursor":"cursor-2","end_cursor":"cursor-2"}}
            """
        case ("DELETE", "\(path)/\(tripsID)", nil):
            status = 202
            body = """
            {"topic_alias_id":"\(tripsID)","topic_id":"\(topicID)","status":"unlinking"}
            """
        default:
            client?.urlProtocol(self, didFailWithError: URLError(.badURL))
            return
        }
        let response = HTTPURLResponse(url: request.url!, statusCode: status, httpVersion: nil, headerFields: nil)!
        client?.urlProtocol(self, didReceive: response, cacheStoragePolicy: .notAllowed)
        client?.urlProtocol(self, didLoad: Data(body.utf8))
        client?.urlProtocolDidFinishLoading(self)
    }
}
