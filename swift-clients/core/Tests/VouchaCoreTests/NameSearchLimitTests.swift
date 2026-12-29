import Foundation
#if canImport(FoundationNetworking)
    import FoundationNetworking
#endif
@testable import VouchaAPI
import VouchaCore
import XCTest

private final class NameSearchLimitProtocol: URLProtocol {
    override class func canInit(with _: URLRequest) -> Bool {
        true
    }

    override class func canonicalRequest(for request: URLRequest) -> URLRequest {
        request
    }

    override func startLoading() {
        // Deliberately return the same response URL for both requests.
        let response = HTTPURLResponse(
            url: URL(string: "https://voucha.test/my%20proxy/api/v1/search")!,
            statusCode: 422, httpVersion: nil, headerFields: nil
        )!
        let body = #"{"code":"NAME_SEARCH_TOO_LONG","limit":2,"message":"Use up to two words"}"#
        client?.urlProtocol(self, didReceive: response, cacheStoragePolicy: .notAllowed)
        client?.urlProtocol(self, didLoad: Data(body.utf8))
        client?.urlProtocolDidFinishLoading(self)
    }

    override func stopLoading() {}
}

final class NameSearchLimitTests: XCTestCase {
    private func makeClient() throws -> APIClient {
        try APIClient(
            config: AppConfig(baseURL: XCTUnwrap(URL(string: "https://voucha.test/my%20proxy/"))),
            cookieStorage: IsolatedHTTPCookieStorage.make(),
            protocolClasses: [NameSearchLimitProtocol.self]
        )
    }

    func testTopicsPreserveTheServerMessageEvenWhenTheResponseURLIsSearch() async throws {
        let client = try makeClient()
        do {
            let _: [String] = try await client.send(.topics(query: "one two three"))
            XCTFail("Expected topic search to fail")
        } catch let VouchaError.apiMessage(status, code, message) {
            XCTAssertEqual(status, 422)
            XCTAssertEqual(code, "NAME_SEARCH_TOO_LONG")
            XCTAssertEqual(message, "Use up to two words")
        }
    }

    func testPrefixedCombinedSearchReportsTheNumericLimit() async throws {
        let client = try makeClient()
        do {
            let _: [String] = try await client.send(.combinedSearch(query: "one two three", group: .sources))
            XCTFail("Expected combined search to fail")
        } catch let error as NameSearchLimitFailure {
            XCTAssertEqual(error.limit, 2)
        }
    }
}
