import Foundation
import VouchaModels

public struct PersonalEvalKey: Codable, Sendable, Identifiable {
    public let id: String
    public let provider: String
    public let lastFour: String

    public func supports(_ suite: PersonalEvalSuite) -> Bool {
        switch suite.provider {
        case "openai", "gemini": provider == suite.provider || provider == "openrouter"
        case "typesafe": provider == "openrouter"
        default: false
        }
    }
}

public struct PersonalEvalSuite: Codable, Sendable, Identifiable {
    public let id: String
    public let promptId: String
    public let classifierSlug: String
    public let createdAt: String
    public let provider: String
    public let production: String
    @RequiredNullable public var preview: String?
    public let sourceVisibilities: [String]
}

public struct PersonalEvalRun: Codable, Sendable, Identifiable {
    public let id: String
    public let setId: String
    public let classifierSlug: String
    public let createdAt: String
    public let model: String
    public let status: String
    public let passed: Int
    public let failed: Int
    public let errors: Int
}

public struct PersonalEvalCase: Codable, Sendable, Identifiable {
    public let id: String
    public let priority: String
    public let required: Bool
    public let expectedLabels: [String]
    public let sourceVisibility: String
    public let pilotAvailable: Bool
    @RequiredNullable public var skipReason: String?
    @RequiredNullable public var sourceDeletedAt: String?
    public let inputSnapshot: [String: DecodedJSONValue]
    public let candidateSnapshot: [[String: DecodedJSONValue]]
}

public struct PersonalEvalOptions: Codable, Sendable {
    public let keys: [PersonalEvalKey]
    public let models: [String: String]
    public let sets: [PersonalEvalSuite]
    public let runs: [PersonalEvalRun]
    @RequiredNullable public var nextCursor: String?
}

public struct PersonalEvalKeys: Codable, Sendable {
    public let results: [PersonalEvalKey]
}

public struct PersonalEvalSavedKey: Codable, Sendable {
    public let key: PersonalEvalKey
}

public struct PersonalEvalRemovedKey: Codable, Sendable {
    public let removed: Bool
}

public struct PersonalEvalAdmission: Codable, Sendable {
    public let id: String
    public let pilotId: String?
}

private struct ProviderKeySubmission: Encodable, CustomDebugStringConvertible {
    let provider: String
    let apiKey: String
    var debugDescription: String {
        "ProviderKeySubmission(redacted)"
    }
}

private struct SuiteCreation: Encodable {
    let rule: String
    let text: String
    let matches: Bool
    let automodAction: String
}

public extension Endpoint {
    private static func personalEvalsPath(_ slug: String) -> String {
        "/api/v1/communities/\(pathSegment(slug))/personal-evals"
    }

    static func personalEvals(_ slug: String, before: String? = nil) -> Endpoint {
        Endpoint(path: personalEvalsPath(slug), queryItems: before.map { [.init(name: "before", value: $0)] } ?? [])
    }

    static func personalEvalCases(_ set: String, before: String? = nil) -> Endpoint {
        Endpoint(
            path: "/api/v1/evals/\(pathSegment(set))/cases",
            queryItems: before.map { [.init(name: "before", value: $0)] } ?? []
        )
    }

    static func saveEvalKey(_ slug: String, provider: String, key: String) -> Endpoint {
        Endpoint(.PUT, path: personalEvalsPath(slug), body: ProviderKeySubmission(provider: provider, apiKey: key))
    }

    static func createEvalSuite(
        _ slug: String, rule: String, text: String, matches: Bool, action: String
    ) -> Endpoint {
        Endpoint(
            .POST, path: personalEvalsPath(slug) + "/suites",
            body: SuiteCreation(rule: rule, text: text, matches: matches, automodAction: action)
        )
    }

    static func runPersonalEval(_ slug: String, set: String, key: String) -> Endpoint {
        Endpoint(.POST, path: personalEvalsPath(slug), body: ["set_id": set, "key_id": key])
    }

    static func myEvalKeys() -> Endpoint {
        Endpoint(path: "/api/v1/my/eval-provider-keys")
    }

    static func removeEvalKey(_ id: String) -> Endpoint {
        Endpoint(.DELETE, path: "/api/v1/my/eval-provider-keys/\(pathSegment(id))")
    }
}
