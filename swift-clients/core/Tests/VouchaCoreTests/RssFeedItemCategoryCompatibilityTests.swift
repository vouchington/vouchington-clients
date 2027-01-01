@testable import VouchaModels
import XCTest

final class RssFeedItemCategoryCompatibilityTests: XCTestCase {
    func testCategoryEncodesOnlyTheTrimmedFields() throws {
        let json = Data(
            #"""
            {
              "id": "cat-1",
              "category_text": "technology",
              "topic": null
            }
            """#
            .utf8
        )

        let category = try makeVouchaDecoder().decode(RssFeedItemCategoryModel.self, from: json)

        XCTAssertEqual(category.id, "cat-1")
        XCTAssertEqual(category.categoryText, "technology")
        XCTAssertNil(category.topic)
        let encoder = JSONEncoder()
        encoder.keyEncodingStrategy = .convertToSnakeCase
        let encoded = try JSONSerialization.jsonObject(with: encoder.encode(category)) as? NSDictionary
        XCTAssertEqual(encoded, try JSONSerialization.jsonObject(with: json) as? NSDictionary)
    }
}
