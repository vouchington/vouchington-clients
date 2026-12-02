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

    /// Every fixture id this client consumes that has a response body (excludes 204/304
    /// no-content statuses). Feeds `ApiFixtureCoverageTests`'s coverage-gate, which asserts
    /// each id is accounted for in `ApiFixtureCoverage.registry`.
    static var swiftBodyFixtures: [FixtureCoverageCandidate] {
        swiftBodyFixtures(in: manifest)
    }

    static func swiftBodyFixtures(in entries: [ApiFixtureManifestEntry]) -> [FixtureCoverageCandidate] {
        entries
            .filter { entry in
                (entry.consumers.contains("swift-core") || entry.consumers.contains("swift-ui")) &&
                    entry.status != 204 && entry.status != 304
            }
            .map { FixtureCoverageCandidate(id: $0.id, pending: $0.isPending) }
    }

    /// Decodes a manifest document. A missing `pending` property means the fixture is not pending.
    static func decodeManifest(_ data: Data) throws -> [ApiFixtureManifestEntry] {
        try JSONDecoder().decode(ApiFixtureManifest.self, from: data).fixtures
    }

    static var swiftRouteFixtures: [ApiFixtureEndpointEntry] {
        swiftRouteFixtures(in: manifest)
    }

    static func swiftRouteFixtures(in entries: [ApiFixtureManifestEntry]) -> [ApiFixtureEndpointEntry] {
        entries
            .filter { entry in
                (entry.consumers.contains("swift-core") || entry.consumers.contains("swift-ui")) &&
                    entry.route != nil
            }
            .map { entry in
                ApiFixtureEndpointEntry(
                    id: entry.id,
                    method: entry.method,
                    path: entry.path,
                    query: entry.query ?? [:],
                    requestBody: entry.requestBody,
                    routeTemplate: entry.route?.routeTemplate ?? "",
                    pending: entry.isPending
                )
            }
    }

    static func optionalQueryValue(_ id: String, _ name: String) -> String? {
        manifestEntry(for: id)?.query?[name]
    }

    /// A query parameter the manifest declares for the fixture's request, for cursor-bearing routes.
    static func queryValue(_ id: String, _ name: String) -> String {
        manifestEntry(for: id)?.query?[name] ?? ""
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

    static func fixtureURL(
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
        return try fixtureURL(bodyFile, root: root)
    }

    static func fixtureURL(_ bodyFile: String, root: URL) throws -> URL {
        try ContractRoot.fixtureURL(bodyFile, root: root)
    }
}

private struct ApiFixtureManifest: Decodable {
    let fixtures: [ApiFixtureManifestEntry]
}

struct ApiFixtureEndpointEntry {
    let id: String
    let method: String
    let path: String
    let query: [String: String]
    let requestBody: JSONValue?
    let routeTemplate: String
    var pending = false
}

struct ApiFixtureManifestEntry: Decodable {
    let id: String
    let method: String
    let path: String
    let query: [String: String]?
    let requestBody: JSONValue?
    let route: ApiFixtureRouteContract?
    let bodyFile: String?
    let consumers: [String]
    let status: Int
    /// Producer flag: the fixture may ship before any client registers it. Absent means false.
    let pending: Bool?

    var isPending: Bool {
        pending ?? false
    }
}

struct ApiFixtureRouteContract: Decodable {
    let routeTemplate: String
}

enum JSONValue: Decodable, Equatable {
    case null
    case bool(Bool)
    case number(Double)
    case string(String)
    case array([JSONValue])
    case object([String: JSONValue])

    init(from decoder: Decoder) throws {
        let container = try decoder.singleValueContainer()
        if container.decodeNil() {
            self = .null
        } else if let value = try? container.decode(Bool.self) {
            self = .bool(value)
        } else if let value = try? container.decode(Double.self) {
            self = .number(value)
        } else if let value = try? container.decode(String.self) {
            self = .string(value)
        } else if let value = try? container.decode([JSONValue].self) {
            self = .array(value)
        } else {
            self = try .object(container.decode([String: JSONValue].self))
        }
    }
}
