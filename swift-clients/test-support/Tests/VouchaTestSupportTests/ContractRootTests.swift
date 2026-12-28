import Foundation
@testable import VouchaTestSupport
import XCTest

final class ContractRootTests: XCTestCase {
    func testRequiresExplicitEnvironment() {
        XCTAssertThrowsError(try ContractRoot.url(environment: [:])) { error in
            let diagnostic = String(describing: error)
            XCTAssertTrue(diagnostic.contains("VOUCHA_CONTRACT_ROOT"), diagnostic)
            XCTAssertTrue(diagnostic.contains("pnpm run contracts:pull"), diagnostic)
        }
    }

    func testInvalidRootExplainsHowToStopReusingIt() {
        let missing = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        XCTAssertThrowsError(try ContractRoot.url(environment: ["VOUCHA_CONTRACT_ROOT": missing.path])) { error in
            let diagnostic = String(describing: error)
            XCTAssertTrue(diagnostic.contains("unset VOUCHA_CONTRACT_ROOT"), diagnostic)
            XCTAssertTrue(diagnostic.contains("pnpm run contracts:pull"), diagnostic)
        }
    }

    func testMissingManifestIdentifiesTheContractRootAndRecoveryCommand() throws {
        let root = try makeContractRoot()
        defer { try? FileManager.default.removeItem(at: root) }
        let path = "api-fixtures/v1/manifest.json"
        try FileManager.default.removeItem(at: root.appendingPathComponent(path))

        XCTAssertThrowsError(try ContractRoot.url(
            environment: ["VOUCHA_CONTRACT_ROOT": root.path],
            requiredPaths: [path]
        )) { error in
            let diagnostic = String(describing: error)
            XCTAssertTrue(diagnostic.contains(path), diagnostic)
            XCTAssertTrue(diagnostic.contains("unset VOUCHA_CONTRACT_ROOT"), diagnostic)
            XCTAssertTrue(diagnostic.contains("VOUCHA_CONTRACT_CACHE_DIR"), diagnostic)
            XCTAssertTrue(diagnostic.contains("pnpm run contracts:pull"), diagnostic)
        }
    }

    func testFixtureURLRejectsEscapePathsAndSymbolicLinks() throws {
        let root = try makeContractRoot()
        defer { try? FileManager.default.removeItem(at: root) }

        for path in ["/outside.json", "../outside.json", "nested/../../outside.json", "nested\\fixture.json"] {
            XCTAssertThrowsError(try ContractRoot.fixtureURL(path, root: root), path)
        }

        let fixtures = root.appendingPathComponent("api-fixtures/v1", isDirectory: true)
        let outside = root.appendingPathComponent("outside.json")
        try Data("{}".utf8).write(to: outside)
        try FileManager.default.createSymbolicLink(
            at: fixtures.appendingPathComponent("linked.json"),
            withDestinationURL: outside
        )
        XCTAssertThrowsError(try ContractRoot.fixtureURL("linked.json", root: root)) { error in
            XCTAssertTrue(String(describing: error).contains("must not contain symbolic links"))
        }
    }

    private func makeContractRoot() throws -> URL {
        let root = FileManager.default.temporaryDirectory
            .appendingPathComponent("vouchington-contract-root-\(UUID().uuidString)", isDirectory: true)
        let fixtures = root.appendingPathComponent("api-fixtures/v1", isDirectory: true)
        try FileManager.default.createDirectory(at: fixtures, withIntermediateDirectories: true)
        try Data("{}".utf8).write(to: fixtures.appendingPathComponent("manifest.json"))
        try Data("{}".utf8).write(to: fixtures.appendingPathComponent("fixture.json"))
        return root
    }
}
