import Foundation
import XCTest

final class ArchiveConfigVerificationTests: XCTestCase {
    func testArchiveRequiresExactReleaseInputsEvenWhenRuntimeDefaultsWouldMatch() throws {
        let example = "0x4AAAAAAAAexample"
        for format in [PropertyListSerialization.PropertyListFormat.binary, .xml] {
            func matches(_ key: String, expected: String, api: String? = "https://voucha.ai") throws -> Bool {
                var info: [String: Any] = ["VOUCHA_TURNSTILE_SITE_KEY": key, "CFBundleIconFiles": ["Icon"]]
                info["VOUCHA_API_BASE_URL"] = api
                let data = try PropertyListSerialization.data(fromPropertyList: info, format: format, options: 0)
                return ArchiveConfigVerification.matches(data, expectedKey: expected)
            }
            XCTAssertTrue(try matches(example, expected: example))
            XCTAssertFalse(try matches(example, expected: example, api: nil))
            XCTAssertFalse(try matches(example, expected: example, api: "https://api.example.invalid"))
            XCTAssertFalse(try matches(example, expected: "other"))
            XCTAssertFalse(try matches(" " + example, expected: example))
            XCTAssertFalse(try matches("", expected: ""))
            let testKey = "1x00000000000000000000AA"
            XCTAssertFalse(try matches(testKey, expected: testKey))
        }
        XCTAssertFalse(ArchiveConfigVerification.matches(Data(), expectedKey: example))
    }
}
