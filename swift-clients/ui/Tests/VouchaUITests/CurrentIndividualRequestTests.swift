import Foundation
import VouchaAPI
import VouchaCore
import VouchaModels
import VouchaTestSupport
import XCTest

@MainActor
final class CurrentIndividualRequestTests: XCTestCase {
    func testCurrentIndividualSendsLookupAndDecodesIdentity() async throws {
        CannedFeedURLProtocol.handlers = [
            "/api/v1/me/individual": (
                Data(#"{"individual":{"id":"current-person","updated_at":"2026-07-02T00:00:00Z"}}"#.utf8),
                200
            )
        ]
        CannedFeedURLProtocol.capturedURLs = []
        defer {
            CannedFeedURLProtocol.handlers = [:]
            CannedFeedURLProtocol.capturedURLs = []
        }
        let client = try APIClient(
            config: AppConfig(baseURL: XCTUnwrap(URL(string: "http://localhost:2999"))),
            cookieStorage: HTTPCookieStorage(),
            protocolClasses: [CannedFeedURLProtocol.self]
        )

        let response: CurrentIndividualFixture<HouseholdIndividual> = try await client.send(.currentIndividual)
        let individual = response.individual

        XCTAssertEqual(individual.id, "current-person")
        XCTAssertNil(individual.userId)
        XCTAssertNil(individual.username)
        XCTAssertEqual(CannedFeedURLProtocol.capturedURLs.map(\.path), ["/api/v1/me/individual"])
        XCTAssertEqual(CannedFeedURLProtocol.capturedMethods, ["GET"])
    }
}
