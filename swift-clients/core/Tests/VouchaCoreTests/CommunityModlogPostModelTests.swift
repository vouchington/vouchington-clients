import Foundation
@testable import VouchaModels
import XCTest

final class CommunityModlogPostModelTests: XCTestCase {
    func testUnknownTitleStateReadsAsUnavailable() throws {
        let states = try JSONDecoder().decode(
            [CommunityModlogTitleState].self,
            from: Data(#"["shown","deleted","unavailable","archived"]"#.utf8)
        )

        XCTAssertEqual(states, [.shown, .deleted, .unavailable, .unavailable])
    }
}
