import Foundation
import VouchaTestSupport
import XCTest

enum ApiFixtureLoader {
    static func data(
        _ id: String,
        file: StaticString = #filePath,
        line: UInt = #line
    ) -> Data {
        guard let entry = manifestEntry(for: id) else {
            XCTFail("\(id) is not declared in api-fixtures/v1/manifest.json.", file: file, line: line)
            return Data("{}".utf8)
        }
        let isSwiftConsumer = entry.consumers.contains("swift-core") || entry.consumers.contains("swift-ui")
        if !isSwiftConsumer {
            XCTFail("\(id) is not marked as a swift-core or swift-ui fixture consumer.", file: file, line: line)
        }

        guard let bodyFile = entry.bodyFile else {
            XCTFail("\(id) does not declare a response body.", file: file, line: line)
            return Data("{}".utf8)
        }

        let path = fixtureURL(bodyFile, file: file, line: line)
        do {
            return try Data(contentsOf: path)
        } catch {
            XCTFail("Failed to read API fixture \(id): \(error)", file: file, line: line)
            return Data("{}".utf8)
        }
    }

    private static func manifestEntry(for id: String) -> ApiFixtureManifestEntry? {
        manifest.first { $0.id == id }
    }

    private static let manifest: [ApiFixtureManifestEntry] = {
        let decoded = Result {
            let manifestURL = try fixtureURL("manifest.json")
            let data = try Data(contentsOf: manifestURL)
            return try JSONDecoder().decode(ApiFixtureManifest.self, from: data).fixtures
        }
        let fixtures = try? decoded.get()
        XCTAssertNotNil(fixtures, "Could not load api-fixtures/v1/manifest.json: \(decoded)")
        return fixtures ?? []
    }()

    private static func fixtureURL(
        _ bodyFile: String,
        file: StaticString,
        line: UInt
    ) -> URL {
        do {
            return try fixtureURL(bodyFile)
        } catch {
            XCTFail("Could not load API fixture \(bodyFile): \(error)", file: file, line: line)
        }
        return FileManager.default.temporaryDirectory
            .appendingPathComponent("missing-api-fixture-\(UUID().uuidString).json")
    }

    static func fixtureURL(_ bodyFile: String) throws -> URL {
        let root = try ContractRoot.url(requiredPaths: ["api-fixtures/v1/manifest.json"])
        return try ContractRoot.fixtureURL(bodyFile, root: root)
    }
}

private struct ApiFixtureManifest: Decodable {
    let fixtures: [ApiFixtureManifestEntry]
}

private struct ApiFixtureManifestEntry: Decodable {
    let id: String
    let bodyFile: String?
    let consumers: [String]
}

/// Ids of the shared producer comment-thread fixtures (`native.comments.*`).
enum CommentFixture {
    static let root = "70000000-0000-7000-8000-000000005400"
    static let a = "70000000-0000-7000-8000-000000005401"
    static let b = "70000000-0000-7000-8000-000000005402"
    static let c = "70000000-0000-7000-8000-000000005403"
}
