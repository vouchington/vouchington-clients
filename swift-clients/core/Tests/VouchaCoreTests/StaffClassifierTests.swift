import Foundation
import VouchaModels
import XCTest

final class StaffClassifierTests: XCTestCase {
    func testClassifierPreservesPromptValuesAndExplicitNullFields() throws {
        let data = ApiFixtureLoader.data("engineering.admin.classifiers.list")
        let original = try XCTUnwrap(JSONSerialization.jsonObject(with: data) as? [String: Any])
        let rows = try XCTUnwrap(original["results"] as? [[String: Any]])
        var row = try XCTUnwrap(rows.first)
        let encoder = JSONEncoder()
        encoder.keyEncodingStrategy = .convertToSnakeCase
        for active in [true, false] {
            if !active {
                row["active_prompt_version"] = NSNull()
                row["activated_at"] = NSNull()
            }
            let classifier = try makeVouchaDecoder().decode(
                StaffClassifier.self, from: JSONSerialization.data(withJSONObject: row)
            )
            XCTAssertEqual(classifier.activePromptVersion?.modelName, active ? "fixture-model" : nil)
            let encoded = try JSONSerialization.jsonObject(with: encoder.encode(classifier))
            XCTAssertEqual(encoded as? NSDictionary, row as NSDictionary)
        }
    }
}
